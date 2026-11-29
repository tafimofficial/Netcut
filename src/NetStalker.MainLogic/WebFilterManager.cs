using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using PacketDotNet;
using SharpPcap;
using SharpPcap.LibPcap;

namespace NetStalker.MainLogic;

public class WebFilterConfig
{
	public bool Enabled { get; set; }

	public bool BlockOnLocalPc { get; set; }

	public List<string> BlockedDomains { get; set; } = new List<string>();
}

/// <summary>
/// Manages website and app-domain filtering across redirected LAN devices (DNS, HTTP Host,
/// TLS SNI, and QUIC/DoT fallback enforcement) as well as optional local PC hosts blocking.
/// </summary>
public static class WebFilterManager
{
	private const string HostsStartMarker = "# >>> NetVanguard WebFilter Start";
	private const string HostsEndMarker = "# <<< NetVanguard WebFilter End";

	private static readonly Dictionary<string, string[]> ServiceAliases = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
	{
		["youtube.com"] = new[] { "youtube.com", "youtu.be", "googlevideo.com", "ytimg.com", "youtubei.googleapis.com", "yt3.ggpht.com", "youtube-nocookie.com" },
		["facebook.com"] = new[] { "facebook.com", "fb.com", "fb.watch", "fbcdn.net", "fbsbx.com", "messenger.com", "m.me" },
		["fb.com"] = new[] { "facebook.com", "fb.com", "fb.watch", "fbcdn.net", "fbsbx.com", "messenger.com", "m.me" },
		["instagram.com"] = new[] { "instagram.com", "cdninstagram.com", "ig.me" },
		["tiktok.com"] = new[] { "tiktok.com", "tiktokv.com", "tiktokcdn.com", "tiktokcdn-us.com", "byteoversea.com", "ibytedtos.com", "muscdn.com", "musical.ly" },
		["twitter.com"] = new[] { "twitter.com", "x.com", "twimg.com", "t.co" },
		["x.com"] = new[] { "x.com", "twitter.com", "twimg.com", "t.co" },
		["netflix.com"] = new[] { "netflix.com", "nflxvideo.net", "nflximg.net", "nflxso.net", "nflxext.com" },
		["reddit.com"] = new[] { "reddit.com", "redd.it", "redditmedia.com", "redditstatic.com" },
		["snapchat.com"] = new[] { "snapchat.com", "sc-cdn.net", "snap-dev.net", "snapkit.co" }
	};

	private static readonly object SyncLock = new object();
	private static volatile HashSet<string> ActiveDomainSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	private static WebFilterConfig CurrentConfig = new WebFilterConfig();

	public static bool Enabled => CurrentConfig.Enabled;

	public static bool BlockOnLocalPc => CurrentConfig.BlockOnLocalPc;

	public static bool IsActive => CurrentConfig.Enabled && ActiveDomainSet.Count > 0;

	public static IReadOnlyList<string> GetBlockedDomainsSnapshot()
	{
		lock (SyncLock)
		{
			return CurrentConfig.BlockedDomains.ToList();
		}
	}

	public static int BlockedCount
	{
		get
		{
			lock (SyncLock)
			{
				return CurrentConfig.BlockedDomains.Count;
			}
		}
	}

	private static string ConfigPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebFilter.json");

	public static string NormalizeDomain(string input)
	{
		if (string.IsNullOrWhiteSpace(input))
		{
			return null;
		}
		string trimmed = input.Trim();
		if (!trimmed.Contains("://"))
		{
			trimmed = "http://" + trimmed;
		}
		if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri uri) || string.IsNullOrWhiteSpace(uri.Host))
		{
			return null;
		}
		string host = uri.Host.Trim('.').ToLowerInvariant();
		if (host.StartsWith("www."))
		{
			host = host.Substring(4);
		}
		else if (host.StartsWith("m.") && host.IndexOf('.', 2) > 0)
		{
			host = host.Substring(2);
		}
		else if (host.StartsWith("web.") && host.IndexOf('.', 4) > 0)
		{
			host = host.Substring(4);
		}
		if (!host.Contains(".") || host.Length > 253)
		{
			return null;
		}
		return host;
	}

	private static void RebuildActiveSet()
	{
		HashSet<string> nextSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string raw in CurrentConfig.BlockedDomains)
		{
			string normalized = NormalizeDomain(raw);
			if (string.IsNullOrEmpty(normalized))
			{
				continue;
			}
			nextSet.Add(normalized);
			if (ServiceAliases.TryGetValue(normalized, out string[] aliases))
			{
				foreach (string alias in aliases)
				{
					nextSet.Add(alias);
				}
			}
		}
		ActiveDomainSet = nextSet;
	}

	public static void Load()
	{
		lock (SyncLock)
		{
			try
			{
				if (File.Exists(ConfigPath))
				{
					WebFilterConfig loaded = JsonSerializer.Deserialize<WebFilterConfig>(File.ReadAllText(ConfigPath));
					if (loaded != null)
					{
						CurrentConfig = loaded;
						CurrentConfig.BlockedDomains ??= new List<string>();
					}
				}
			}
			catch
			{
				CurrentConfig = new WebFilterConfig();
			}
			RebuildActiveSet();
		}
	}

	public static string UpdateAndSave(bool enabled, bool blockOnLocalPc, IEnumerable<string> domains)
	{
		lock (SyncLock)
		{
			List<string> cleaned = new List<string>();
			HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			if (domains != null)
			{
				foreach (string item in domains)
				{
					string norm = NormalizeDomain(item);
					if (!string.IsNullOrEmpty(norm) && seen.Add(norm))
					{
						cleaned.Add(norm);
					}
				}
			}

			CurrentConfig.Enabled = enabled;
			CurrentConfig.BlockOnLocalPc = blockOnLocalPc;
			CurrentConfig.BlockedDomains = cleaned;
			RebuildActiveSet();

			try
			{
				File.WriteAllText(ConfigPath, JsonSerializer.Serialize(CurrentConfig, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch
			{
			}
		}

		return ApplyLocalPcHostsFilter();
	}

	public static string ApplyLocalPcHostsFilter()
	{
		try
		{
			string hostsPath = Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");
			if (!File.Exists(hostsPath))
			{
				return null;
			}

			string[] lines = File.ReadAllLines(hostsPath);
			List<string> output = new List<string>(lines.Length + 32);
			bool skipping = false;
			bool hadSection = false;
			foreach (string line in lines)
			{
				if (line.Trim().Equals(HostsStartMarker, StringComparison.Ordinal))
				{
					skipping = true;
					hadSection = true;
					continue;
				}
				if (line.Trim().Equals(HostsEndMarker, StringComparison.Ordinal))
				{
					skipping = false;
					hadSection = true;
					continue;
				}
				if (!skipping)
				{
					output.Add(line);
				}
			}

			// Trim trailing blank lines cleanly
			while (output.Count > 0 && string.IsNullOrWhiteSpace(output[output.Count - 1]))
			{
				output.RemoveAt(output.Count - 1);
			}

			HashSet<string> active = ActiveDomainSet;
			bool shouldWriteBlock = CurrentConfig.Enabled && CurrentConfig.BlockOnLocalPc && active.Count > 0;
			if (!hadSection && !shouldWriteBlock)
			{
				return null;
			}

			if (shouldWriteBlock)
			{
				output.Add(string.Empty);
				output.Add(HostsStartMarker);
				foreach (string domain in active.OrderBy((string d) => d, StringComparer.OrdinalIgnoreCase))
				{
					output.Add("0.0.0.0 " + domain);
					if (!domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
					{
						output.Add("0.0.0.0 www." + domain);
					}
					if (!domain.StartsWith("m.", StringComparison.OrdinalIgnoreCase))
					{
						output.Add("0.0.0.0 m." + domain);
					}
				}
				output.Add(HostsEndMarker);
			}

			File.WriteAllLines(hostsPath, output, Encoding.UTF8);
			FlushLocalDnsCache();
			return null;
		}
		catch (Exception ex)
		{
			return ex.Message;
		}
	}

	private static void FlushLocalDnsCache()
	{
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo("ipconfig", "/flushdns")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				WindowStyle = ProcessWindowStyle.Hidden
			};
			using Process proc = Process.Start(psi);
		}
		catch
		{
		}
	}

	public static bool IsDomainBlocked(string host)
	{
		if (string.IsNullOrWhiteSpace(host))
		{
			return false;
		}
		HashSet<string> set = ActiveDomainSet;
		if (set.Count == 0)
		{
			return false;
		}

		string clean = host.Trim().TrimEnd('.');
		if (set.Contains(clean))
		{
			return true;
		}

		int dotIndex = clean.IndexOf('.');
		while (dotIndex >= 0 && dotIndex + 1 < clean.Length)
		{
			string parent = clean.Substring(dotIndex + 1);
			if (set.Contains(parent))
			{
				return true;
			}
			dotIndex = clean.IndexOf('.', dotIndex + 1);
		}
		return false;
	}

	/// <summary>
	/// Inspects outbound packets from a redirected device and blocks matching domains
	/// across DNS queries, HTTP Host headers, TLS ClientHello SNI, and QUIC/DoT fallback ports.
	/// </summary>
	public static bool ShouldBlockOutbound(EthernetPacket ethPacket, Device device, LibPcapLiveDevice brDevice)
	{
		if (!IsActive || ethPacket == null)
		{
			return false;
		}

		IPv4Packet ipPacket = ethPacket.Extract<IPv4Packet>();
		if (ipPacket == null)
		{
			return false;
		}

		if (ipPacket.Protocol == ProtocolType.Udp)
		{
			UdpPacket udp = ipPacket.Extract<UdpPacket>();
			if (udp == null)
			{
				return false;
			}

			// Enforce TCP/443 fallback so YouTube/Facebook apps cannot bypass SNI inspection via QUIC/DoT
			if (udp.DestinationPort == 443 || udp.DestinationPort == 853)
			{
				return true;
			}

			if (udp.DestinationPort == 53 && TryParseDnsQuery(udp.PayloadData, out string qname, out int questionEnd) && IsDomainBlocked(qname))
			{
				TrySendDnsNxDomain(ipPacket, udp, udp.PayloadData, questionEnd, device, brDevice);
				return true;
			}
			return false;
		}

		if (ipPacket.Protocol == ProtocolType.Tcp)
		{
			TcpPacket tcp = ipPacket.Extract<TcpPacket>();
			if (tcp == null)
			{
				return false;
			}

			if (tcp.DestinationPort == 853)
			{
				return true;
			}

			byte[] payload = tcp.PayloadData;
			if (payload == null || payload.Length == 0)
			{
				return false;
			}

			if (tcp.DestinationPort == 443)
			{
				string sni = ExtractTlsSni(payload);
				if (IsDomainBlocked(sni))
				{
					TrySendTcpReset(ipPacket, tcp, device, brDevice);
					return true;
				}
			}
			else if (tcp.DestinationPort == 80)
			{
				string httpHost = ExtractHttpHost(payload);
				if (IsDomainBlocked(httpHost))
				{
					TrySendTcpReset(ipPacket, tcp, device, brDevice);
					return true;
				}
			}
		}

		return false;
	}

	private static bool TryParseDnsQuery(byte[] data, out string qname, out int questionEndOffset)
	{
		qname = null;
		questionEndOffset = 0;
		if (data == null || data.Length < 17)
		{
			return false;
		}
		if ((data[2] & 0x80) != 0)
		{
			return false;
		}
		int qdCount = (data[4] << 8) | data[5];
		if (qdCount < 1)
		{
			return false;
		}

		int pos = 12;
		StringBuilder sb = new StringBuilder(64);
		while (pos < data.Length)
		{
			int labelLen = data[pos++];
			if (labelLen == 0)
			{
				if (pos + 4 <= data.Length)
				{
					questionEndOffset = pos + 4;
					qname = sb.ToString();
					return !string.IsNullOrEmpty(qname);
				}
				return false;
			}
			if ((labelLen & 0xC0) != 0 || pos + labelLen > data.Length)
			{
				return false;
			}
			if (sb.Length > 0)
			{
				sb.Append('.');
			}
			sb.Append(Encoding.ASCII.GetString(data, pos, labelLen));
			pos += labelLen;
			if (sb.Length > 255)
			{
				return false;
			}
		}
		return false;
	}

	private static string ExtractTlsSni(byte[] data)
	{
		if (data == null || data.Length < 43)
		{
			return null;
		}
		if (data[0] != 0x16 || data[1] != 0x03)
		{
			return null;
		}
		int pos = 5;
		if (pos + 4 > data.Length || data[pos] != 0x01)
		{
			return null;
		}
		pos += 4 + 2 + 32;
		if (pos >= data.Length)
		{
			return null;
		}

		int sessionIdLen = data[pos++];
		pos += sessionIdLen;
		if (pos + 2 > data.Length)
		{
			return null;
		}

		int cipherLen = (data[pos] << 8) | data[pos + 1];
		pos += 2 + cipherLen;
		if (pos >= data.Length)
		{
			return null;
		}

		int compLen = data[pos++];
		pos += compLen;
		if (pos + 2 > data.Length)
		{
			return null;
		}

		int extTotalLen = (data[pos] << 8) | data[pos + 1];
		pos += 2;
		int extEnd = Math.Min(data.Length, pos + extTotalLen);

		while (pos + 4 <= extEnd)
		{
			int extType = (data[pos] << 8) | data[pos + 1];
			int extLen = (data[pos + 2] << 8) | data[pos + 3];
			pos += 4;
			if (pos + extLen > extEnd)
			{
				break;
			}
			if (extType == 0x0000)
			{
				if (extLen < 5)
				{
					return null;
				}
				int sniPos = pos + 2;
				while (sniPos + 3 <= pos + extLen)
				{
					byte nameType = data[sniPos];
					int nameLen = (data[sniPos + 1] << 8) | data[sniPos + 2];
					sniPos += 3;
					if (sniPos + nameLen > pos + extLen)
					{
						break;
					}
					if (nameType == 0 && nameLen > 0)
					{
						return Encoding.ASCII.GetString(data, sniPos, nameLen);
					}
					sniPos += nameLen;
				}
				return null;
			}
			pos += extLen;
		}
		return null;
	}

	private static string ExtractHttpHost(byte[] data)
	{
		if (data == null || data.Length < 16)
		{
			return null;
		}
		byte first = data[0];
		if (first != 'G' && first != 'P' && first != 'H' && first != 'D' && first != 'O' && first != 'C')
		{
			return null;
		}
		int len = Math.Min(data.Length, 1024);
		string head = Encoding.ASCII.GetString(data, 0, len);
		int idx = head.IndexOf("\r\nHost:", StringComparison.OrdinalIgnoreCase);
		if (idx < 0)
		{
			idx = head.IndexOf("\nHost:", StringComparison.OrdinalIgnoreCase);
		}
		if (idx < 0)
		{
			return null;
		}
		int colon = head.IndexOf(':', idx);
		if (colon < 0)
		{
			return null;
		}
		int start = colon + 1;
		int end = head.IndexOfAny(new[] { '\r', '\n' }, start);
		string host = (end > start ? head.Substring(start, end - start) : head.Substring(start)).Trim();
		int portIdx = host.IndexOf(':');
		return portIdx > 0 ? host.Substring(0, portIdx) : host;
	}

	private static void TrySendDnsNxDomain(IPv4Packet queryIp, UdpPacket queryUdp, byte[] queryData, int questionEnd, Device device, LibPcapLiveDevice brDevice)
	{
		if (brDevice == null || !brDevice.Opened || device?.MAC == null || questionEnd <= 12)
		{
			return;
		}
		try
		{
			byte[] dnsResp = new byte[questionEnd];
			Array.Copy(queryData, 0, dnsResp, 0, questionEnd);
			dnsResp[2] = 0x81; // Response, Recursion Desired
			dnsResp[3] = 0x83; // Recursion Available, RCODE = 3 (NXDOMAIN)
			dnsResp[4] = 0x00;
			dnsResp[5] = 0x01; // QDCOUNT = 1
			for (int i = 6; i < 12; i++)
			{
				dnsResp[i] = 0x00;
			}

			UdpPacket replyUdp = new UdpPacket(queryUdp.DestinationPort, queryUdp.SourcePort)
			{
				PayloadData = dnsResp
			};
			IPv4Packet replyIp = new IPv4Packet(queryIp.DestinationAddress, queryIp.SourceAddress)
			{
				Protocol = ProtocolType.Udp,
				TimeToLive = 64,
				PayloadPacket = replyUdp
			};
			EthernetPacket replyEth = new EthernetPacket(brDevice.MacAddress, device.MAC, EthernetType.IPv4)
			{
				PayloadPacket = replyIp
			};
			replyUdp.UpdateUdpChecksum();
			replyIp.UpdateIPChecksum();
			brDevice.SendPacket(replyEth.Bytes);
		}
		catch
		{
		}
	}

	private static void TrySendTcpReset(IPv4Packet origIp, TcpPacket origTcp, Device device, LibPcapLiveDevice brDevice)
	{
		if (brDevice == null || !brDevice.Opened || device?.MAC == null)
		{
			return;
		}
		try
		{
			int payloadLen = origTcp.PayloadData?.Length ?? 0;
			TcpPacket rstTcp = new TcpPacket(origTcp.DestinationPort, origTcp.SourcePort)
			{
				Reset = true,
				Acknowledgment = true,
				SequenceNumber = origTcp.AcknowledgmentNumber,
				AcknowledgmentNumber = origTcp.SequenceNumber + (uint)Math.Max(1, payloadLen),
				WindowSize = 0
			};
			IPv4Packet rstIp = new IPv4Packet(origIp.DestinationAddress, origIp.SourceAddress)
			{
				Protocol = ProtocolType.Tcp,
				TimeToLive = 64,
				PayloadPacket = rstTcp
			};
			EthernetPacket rstEth = new EthernetPacket(brDevice.MacAddress, device.MAC, EthernetType.IPv4)
			{
				PayloadPacket = rstIp
			};
			rstTcp.UpdateTcpChecksum();
			rstIp.UpdateIPChecksum();
			brDevice.SendPacket(rstEth.Bytes);
		}
		catch
		{
		}
	}
}
