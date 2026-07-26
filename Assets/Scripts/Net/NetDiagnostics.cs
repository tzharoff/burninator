using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

/// <summary>
/// Works out which of this machine's addresses a buddy can actually dial, so nobody has to guess.
///
/// The classic failure is sending your PUBLIC ip (the one whatismyipaddress.com shows). That is
/// your router, not your PC. Without a port-forward the router has no NAT entry for the incoming
/// packet and silently drops it, so the client just times out with no error to go on.
/// </summary>
public static class NetDiagnostics
{
    public enum Kind
    {
        /// <summary>Same machine only. Great for testing two instances side by side.</summary>
        Loopback,

        /// <summary>Same house / same wifi only. Meaningless over the internet.</summary>
        Lan,

        /// <summary>Tailscale, ZeroTier, Radmin and friends. This is the one to send.</summary>
        Overlay,

        /// <summary>Unrecognised, but shown anyway - it might still be the right one.</summary>
        Other,

        /// <summary>Never worth showing (link-local autoconfiguration addresses).</summary>
        Hidden
    }

    public struct Entry
    {
        public string address;
        public string adapter;
        public Kind kind;

        public string Label
        {
            get
            {
                switch (kind)
                {
                    case Kind.Overlay: return "SEND THIS ONE  (" + adapter + ")";
                    case Kind.Lan: return "same network only  (" + adapter + ")";
                    case Kind.Loopback: return "this machine only (testing)";
                    default: return "unrecognised - try it  (" + adapter + ")";
                }
            }
        }
    }

    static List<Entry> cache;

    public static IReadOnlyList<Entry> LocalAddresses(bool refresh = false)
    {
        if (cache != null && !refresh) return cache;

        cache = new List<Entry>();

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;

                string adapter = nic.Name ?? "";
                string desc = nic.Description ?? "";

                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;   // IPv4 only

                    string ip = ua.Address.ToString();
                    var kind = Classify(ip, adapter + " " + desc);
                    if (kind == Kind.Hidden) continue;

                    cache.Add(new Entry
                    {
                        address = ip,
                        adapter = string.IsNullOrEmpty(adapter) ? desc : adapter,
                        kind = kind
                    });
                }
            }
        }
        catch
        {
            // Some platforms / permission setups refuse interface enumeration. Not fatal.
        }

        if (cache.Count == 0)
        {
            try
            {
                foreach (var a in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (a.AddressFamily == AddressFamily.InterNetwork)
                        cache.Add(new Entry { address = a.ToString(), adapter = "host", kind = Classify(a.ToString(), "") });
            }
            catch { }
        }

        // Overlay addresses first - those are the ones worth sending.
        cache.Sort((x, y) => Rank(x.kind).CompareTo(Rank(y.kind)));
        return cache;
    }

    static int Rank(Kind k)
    {
        switch (k)
        {
            case Kind.Overlay: return 0;
            case Kind.Lan: return 1;
            case Kind.Other: return 2;
            case Kind.Loopback: return 3;
            default: return 4;
        }
    }

    static Kind Classify(string ip, string adapterText)
    {
        if (ip.StartsWith("127.")) return Kind.Loopback;

        string lower = (adapterText ?? "").ToLowerInvariant();
        if (lower.Contains("tailscale") || lower.Contains("zerotier") || lower.Contains("radmin") ||
            lower.Contains("hamachi") || lower.Contains("wireguard") || lower.Contains("netbird") ||
            lower.Contains("softether") || lower.Contains("nebula") || lower.Contains("husarnet"))
            return Kind.Overlay;

        var parts = ip.Split('.');
        if (parts.Length == 4 && int.TryParse(parts[0], out int a) && int.TryParse(parts[1], out int b))
        {
            // Known mesh-VPN address ranges, so we recognise them even if the adapter is renamed.
            if (a == 100 && b >= 64 && b <= 127) return Kind.Overlay;   // Tailscale / NetBird (CGNAT)
            if (a == 25) return Kind.Overlay;                            // Hamachi
            if (a == 26) return Kind.Overlay;                            // Radmin VPN

            if (a == 169 && b == 254) return Kind.Hidden;                // link-local, never useful

            if (a == 10) return Kind.Lan;
            if (a == 192 && b == 168) return Kind.Lan;
            if (a == 172 && b >= 16 && b <= 31) return Kind.Lan;
        }
        return Kind.Other;
    }

    /// <summary>The address most likely to work for a remote friend, or null if there isn't one.</summary>
    public static string BestAddress()
    {
        foreach (var e in LocalAddresses())
            if (e.kind == Kind.Overlay) return e.address;
        return null;
    }

    /// <summary>One-line guidance for the host screen.</summary>
    public static string HostAdvice()
    {
        string best = BestAddress();
        if (!string.IsNullOrEmpty(best))
            return "Send your buddy:  " + best;

        return "No Tailscale/ZeroTier address found. Install Tailscale on both machines, or forward "
             + "UDP to this PC. Do NOT send your public 'what is my IP' address - that is your "
             + "router, and it will drop the connection.";
    }
}
