using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using NetStalker.Properties;

namespace NetStalker;

public class VendorAPI
{
	private static string Token;

	private static HttpClient HttpClient;

	private static readonly HttpClient FallbackHttpClient = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(2.5)
	};

	private static readonly object ClientLock = new object();

	private static readonly ConcurrentDictionary<string, string> VendorCache = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static bool HttpClientReady;

	private static void InitHttpClient()
	{
		lock (ClientLock)
		{
			if (HttpClientReady)
			{
				return;
			}
			HttpClient = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(2.5)
			};
			if (!string.IsNullOrEmpty(Token))
			{
				HttpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
			}
			HttpClientReady = true;
		}
	}

	private static VendorClass CreateVendorResult(string orgName)
	{
		return new VendorClass
		{
			data = new VendorClass.Data
			{
				organization_name = orgName
			}
		};
	}

	public static string TryGetCachedVendor(string MAC)
	{
		if (string.IsNullOrEmpty(MAC))
		{
			return null;
		}
		string cleanMac = MAC.Replace("-", ":");
		string ouiPrefix = ((cleanMac.Length >= 8) ? cleanMac.Substring(0, 8) : cleanMac);
		return VendorCache.TryGetValue(ouiPrefix, out var cachedVendor) ? cachedVendor : null;
	}

	public static async Task<VendorClass> GetVendorInfo(string MAC)
	{
		if (string.IsNullOrEmpty(MAC))
		{
			return null;
		}
		string cleanMac = MAC.Replace("-", ":");
		string ouiPrefix = ((cleanMac.Length >= 8) ? cleanMac.Substring(0, 8) : cleanMac);
		if (VendorCache.TryGetValue(ouiPrefix, out var cachedVendor))
		{
			return string.IsNullOrEmpty(cachedVendor) ? null : CreateVendorResult(cachedVendor);
		}
		if (string.IsNullOrEmpty(Token) && !string.IsNullOrEmpty(Settings.Default.APIToken))
		{
			Token = Settings.Default.APIToken;
		}
		if (!HttpClientReady)
		{
			InitHttpClient();
		}
		if (!string.IsNullOrEmpty(Token))
		{
			try
			{
				HttpResponseMessage httpResponseMessage = await HttpClient.GetAsync(new Uri("https://api.macvendors.com/v1/lookup/" + ouiPrefix)).ConfigureAwait(false);
				if (httpResponseMessage.IsSuccessStatusCode)
				{
					VendorClass vendorClass = JsonSerializer.Deserialize<VendorClass>(await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false));
					if (vendorClass != null && !string.IsNullOrEmpty(vendorClass.data?.organization_name))
					{
						VendorCache[ouiPrefix] = vendorClass.data.organization_name;
						return vendorClass;
					}
				}
			}
			catch
			{
			}
		}
		try
		{
			HttpResponseMessage httpResponseMessage2 = await FallbackHttpClient.GetAsync(new Uri("https://api.maclookup.app/v2/macs/" + cleanMac)).ConfigureAwait(false);
			if (httpResponseMessage2.IsSuccessStatusCode)
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(await httpResponseMessage2.Content.ReadAsStringAsync().ConfigureAwait(false));
				if (jsonDocument.RootElement.TryGetProperty("company", out var value))
				{
					string text2 = value.GetString();
					if (!string.IsNullOrEmpty(text2))
					{
						VendorCache[ouiPrefix] = text2;
						return CreateVendorResult(text2);
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}
}
