using System.Collections;
using System.Net.NetworkInformation;
using UnityEngine;

// UnityEngine has its own Ping class (a simple ICMP helper for multiplayer server browsers), so
// the unqualified name is ambiguous here. Alias the BCL one, which gives us reply status codes.
using SysPing = System.Net.NetworkInformation.Ping;

/// <summary>
/// ICMP reachability test, run alongside a join attempt.
///
/// Why this matters: "connection timed out" has two completely different causes that look
/// identical from inside the game.
///
///   ping SUCCEEDS, game times out  ->  the machine is reachable, so the network is fine.
///                                      The host is not hosting, or its firewall is dropping
///                                      UDP on the game port.
///
///   ping FAILS                     ->  the machine is not reachable at all. Wrong address,
///                                      not on the same tailnet, or the host is offline.
///                                      Nothing about the game can fix this.
///
/// Without this split you end up debugging the wrong layer, which is exactly what happened here.
/// </summary>
public static class NetProbe
{
    class Result
    {
        public volatile bool done;
        public volatile bool success;
        public long roundtripMs;
        public string status = "";
    }

    /// <summary>
    /// Pings the address on a worker thread and writes the verdict into NetLog.
    /// Drive it with StartCoroutine so all logging happens on the main thread.
    /// </summary>
    public static IEnumerator PingAndReport(string address, int port, float timeoutSeconds = 6f)
    {
        if (string.IsNullOrEmpty(address))
            yield break;

        NetLog.Info("Probing " + address + " with ICMP (ignores the game port entirely)...");

        var result = new Result();

        // System.Net Ping blocks, so keep it off the main thread.
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                using (var ping = new SysPing())
                {
                    var reply = ping.Send(address, 3000);
                    if (reply == null)
                    {
                        result.status = "no reply object";
                    }
                    else
                    {
                        result.status = reply.Status.ToString();
                        result.roundtripMs = reply.RoundtripTime;
                        result.success = reply.Status == IPStatus.Success;
                    }
                }
            }
            catch (System.Exception e)
            {
                result.status = e.GetType().Name + ": " + e.Message;
            }
            finally
            {
                result.done = true;
            }
        });

        thread.IsBackground = true;
        thread.Start();

        float started = Time.realtimeSinceStartup;
        while (!result.done && Time.realtimeSinceStartup - started < timeoutSeconds)
            yield return null;

        if (!result.done)
        {
            NetLog.Warn("ICMP probe did not finish in time - inconclusive.");
            yield break;
        }

        if (result.success)
        {
            NetLog.Info(string.Format("ICMP reply from {0} in {1}ms - THE MACHINE IS REACHABLE.",
                                      address, result.roundtripMs));
            NetLog.Warn("So the network path is fine. If the join still times out, it is one of:");
            NetLog.Warn("  1. The host has not actually pressed HOST, or is sitting on the menu.");
            NetLog.Warn("  2. The host's Windows Firewall is blocking UDP " + port + " for Unity. "
                      + "Allow it on BOTH Private and Public networks - a mesh VPN adapter is "
                      + "usually classified Public, and allowing only Private silently blocks this.");
            NetLog.Warn("  3. The host is listening on a different port.");
        }
        else
        {
            NetLog.Error(string.Format("ICMP probe failed ({0}) - THE MACHINE IS NOT REACHABLE.",
                                       result.status));
            NetLog.Error("This is a network problem, not a game problem. Check, in order:");
            NetLog.Error("  1. Are you both on the SAME tailnet? Installing Tailscale separately is "
                       + "not enough - one of you must invite the other, or share the machine.");
            NetLog.Error("  2. Does the host appear in your Tailscale device list with a green dot?");
            NetLog.Error("  3. Is that address current? Tailscale addresses are stable, but a "
                       + "reinstall or a different machine will change it.");
            NetLog.Error("  4. Confirm from a terminal:  tailscale ping " + address);
        }
    }
}
