#!/bin/bash
# Multi-process co-op lifecycle test.
#
# One dedicated server, several clients, driven entirely from the command line so the slot
# allocator, disconnect cleanup and zero-player reset can be observed in the server log.

ROOT="$(cd "$(dirname "$0")/.." && pwd)"

# macOS player by default. On Windows point SPOODERS_BIN at the built .exe.
BIN="${SPOODERS_BIN:-$ROOT/Builds/DesktopTest/Spooders.app/Contents/MacOS/SPOODERS}"
PORT=7777

# Logs/ is already gitignored.
LOGS="$ROOT/Logs/coop-tests"

rm -rf "$LOGS"; mkdir -p "$LOGS"
pkill -f "Spooders.app/Contents/MacOS" 2>/dev/null
sleep 1

fail=0
pass()  { echo "  PASS  $1"; }
bad()   { echo "  FAIL  $1"; fail=$((fail+1)); }

# Wait up to $2 seconds for regex $1 in file $3.
waitfor() {
  local pattern="$1" limit="$2" file="$3" waited=0
  while [ "$waited" -lt "$limit" ]; do
    grep -qE "$pattern" "$file" 2>/dev/null && return 0
    sleep 1; waited=$((waited+1))
  done
  return 1
}

start_client() {   # $1 = name
  "$BIN" -batchmode -nographics -connect 127.0.0.1 -port $PORT \
         -logFile "$LOGS/$1.log" &
  echo $!
}

echo "=== S1  server starts and listens ==="
"$BIN" -batchmode -nographics -server -port $PORT -logFile "$LOGS/server.log" &
SERVER_PID=$!
if waitfor "Listening on 0\.0\.0\.0:$PORT" 60 "$LOGS/server.log"; then
  pass "server listening"
else
  bad "server never reported listening"; echo "--- server log ---"; tail -40 "$LOGS/server.log"; exit 1
fi

echo "=== S2  first client gets slot 0 ==="
C1=$(start_client client1)
if waitfor "assigned spawn slot 0" 60 "$LOGS/server.log"; then pass "client1 -> slot 0"
else bad "client1 never got slot 0"; fi

echo "=== S3  second client gets a distinct slot 1 ==="
C2=$(start_client client2)
if waitfor "assigned spawn slot 1" 60 "$LOGS/server.log"; then pass "client2 -> slot 1"
else bad "client2 did not get slot 1"; fi

echo "=== S4  disconnect releases the slot ==="
kill -TERM $C1 2>/dev/null
if waitfor "released spawn slot 0" 30 "$LOGS/server.log"; then pass "slot 0 released on disconnect"
else bad "slot 0 was not released"; fi

echo "=== S5  a new client reuses the freed slot (not an ever-climbing index) ==="
C3=$(start_client client3)
if waitfor "assigned spawn slot 0" 60 "$LOGS/server.log" && \
   [ "$(grep -c 'assigned spawn slot 0' "$LOGS/server.log")" -ge 2 ]; then
  pass "slot 0 reused by client3"
else
  bad "freed slot was not reused"
fi

if grep -qE "assigned spawn slot ([2-9]|[0-9]{2,})" "$LOGS/server.log"; then
  bad "slot index climbed past the number of concurrent players"
else
  pass "slot indices stayed bounded"
fi

echo "=== S6  both remaining clients drop together -> zero-player reset ==="
kill -TERM $C2 $C3 2>/dev/null
if waitfor "Last player left - resetting to a clean match" 40 "$LOGS/server.log"; then
  pass "zero-player reset fired"
else
  bad "no zero-player reset"
fi

echo "=== S7  server still alive and responsive after the churn ==="
if kill -0 $SERVER_PID 2>/dev/null; then pass "server process survived"
else bad "server died during the run"; fi

C4=$(start_client client4)
if waitfor "assigned spawn slot 0" 60 "$LOGS/server.log" && \
   [ "$(grep -c 'assigned spawn slot 0' "$LOGS/server.log")" -ge 3 ]; then
  pass "server accepted a join after reset"
else
  bad "server would not accept a join after reset"
fi
kill -TERM $C4 2>/dev/null

echo "=== S8  SIGTERM shuts the session down cleanly ==="
kill -TERM $SERVER_PID 2>/dev/null
if waitfor "Process is shutting down" 30 "$LOGS/server.log"; then
  pass "clean shutdown on SIGTERM"
else
  bad "no clean shutdown message"
fi

echo "=== S9  no exceptions anywhere in the server log ==="
if grep -nE "NullReferenceException|IndexOutOfRange|Exception:" "$LOGS/server.log"; then
  bad "exceptions in server log"
else
  pass "server log clean of exceptions"
fi

pkill -f "Spooders.app/Contents/MacOS" 2>/dev/null

echo
echo "=================================="
[ "$fail" -eq 0 ] && echo "ALL CHECKS PASSED" || echo "$fail CHECK(S) FAILED"
echo "logs: $LOGS"
exit $fail
