using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NetStalker.MainLogic;

public class PowerLidBackup
{
	public string SchemeGuid { get; set; }

	public int OriginalAcIndex { get; set; } = 1;

	public int OriginalDcIndex { get; set; } = 1;
}

public class BackgroundGuardSettings
{
	public bool KeepAwakeOnLidClose { get; set; } = true;
}

/// <summary>
/// Keeps NetVanguard executing smoothly while Windows is locked, during Modern Standby,
/// and when the laptop lid is closed (safely backing up and restoring Windows lid-close power settings).
/// </summary>
public static class PowerKeepAwakeManager
{
	private const string SubButtonsGuid = "4f971e89-eebd-4455-a8de-9e59040e7347";
	private const string LidActionGuid = "5ca83367-6e45-459f-a27b-476b1d01c936";

	private const uint ES_SYSTEM_REQUIRED = 0x00000001u;
	private const uint ES_CONTINUOUS = 0x80000000u;

	private const uint POWER_REQUEST_CONTEXT_VERSION = 0u;
	private const uint POWER_REQUEST_CONTEXT_SIMPLE_STRING = 1u;

	private enum PowerRequestType
	{
		PowerRequestDisplayRequired = 0,
		PowerRequestSystemRequired = 1,
		PowerRequestAwayModeRequired = 2,
		PowerRequestExecutionRequired = 3
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct REASON_CONTEXT
	{
		public uint Version;
		public uint Flags;
		[MarshalAs(UnmanagedType.LPWStr)]
		public string SimpleReasonString;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern uint SetThreadExecutionState(uint esFlags);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr PowerCreateRequest(ref REASON_CONTEXT context);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PowerSetRequest(IntPtr powerRequest, PowerRequestType requestType);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PowerClearRequest(IntPtr powerRequest, PowerRequestType requestType);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CloseHandle(IntPtr hObject);

	private static readonly IntPtr InvalidHandle = new IntPtr(-1);
	private static readonly object SyncLock = new object();
	private static IntPtr _powerRequestHandle = IntPtr.Zero;
	private static bool _systemReqActive;
	private static bool _execReqActive;
	private static bool _lidOverrideApplied;

	public static bool KeepAwakeOnLidClose { get; private set; } = true;

	public static bool ExecutionGuardActive
	{
		get
		{
			lock (SyncLock)
			{
				return _systemReqActive || _execReqActive;
			}
		}
	}

	public static bool LidOverrideApplied
	{
		get
		{
			lock (SyncLock)
			{
				return _lidOverrideApplied;
			}
		}
	}

	private static string SettingsPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BackgroundGuard.json");

	private static string BackupPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PowerLidBackup.json");

	public static void LoadAndInitialize()
	{
		lock (SyncLock)
		{
			try
			{
				if (File.Exists(SettingsPath))
				{
					BackgroundGuardSettings loaded = JsonSerializer.Deserialize<BackgroundGuardSettings>(File.ReadAllText(SettingsPath));
					if (loaded != null)
					{
						KeepAwakeOnLidClose = loaded.KeepAwakeOnLidClose;
					}
				}
			}
			catch
			{
				KeepAwakeOnLidClose = true;
			}

			AcquireExecutionKeepAwakeLocked();
			if (KeepAwakeOnLidClose)
			{
				ApplyLidDoNothingLocked();
			}
		}
	}

	public static void SetKeepAwakeOnLidClose(bool enabled)
	{
		lock (SyncLock)
		{
			KeepAwakeOnLidClose = enabled;
			try
			{
				File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new BackgroundGuardSettings { KeepAwakeOnLidClose = enabled }, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch
			{
			}

			AcquireExecutionKeepAwakeLocked();
			if (enabled)
			{
				ApplyLidDoNothingLocked();
			}
			else
			{
				RestoreLidPolicyLocked();
			}
		}
	}

	public static void RefreshAfterResume()
	{
		lock (SyncLock)
		{
			AcquireExecutionKeepAwakeLocked();
			if (KeepAwakeOnLidClose)
			{
				string schemeGuid = GetActiveSchemeGuid();
				if (!string.IsNullOrEmpty(schemeGuid) && TryReadLidIndexes(schemeGuid, out int acIdx, out int dcIdx) && acIdx == 0 && dcIdx == 0)
				{
					_lidOverrideApplied = true;
					return;
				}
				ApplyLidDoNothingLocked();
			}
		}
	}

	public static void RestoreOnExit()
	{
		lock (SyncLock)
		{
			RestoreLidPolicyLocked();
			ReleaseExecutionKeepAwakeLocked();
		}
	}

	private static void AcquireExecutionKeepAwakeLocked()
	{
		try
		{
			SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
		}
		catch
		{
		}

		try
		{
			if (_powerRequestHandle == IntPtr.Zero || _powerRequestHandle == InvalidHandle)
			{
				REASON_CONTEXT ctx = new REASON_CONTEXT
				{
					Version = POWER_REQUEST_CONTEXT_VERSION,
					Flags = POWER_REQUEST_CONTEXT_SIMPLE_STRING,
					SimpleReasonString = "NetVanguard network guardian and auto-reconnect background protection"
				};
				_powerRequestHandle = PowerCreateRequest(ref ctx);
			}

			if (_powerRequestHandle != IntPtr.Zero && _powerRequestHandle != InvalidHandle)
			{
				if (!_systemReqActive)
				{
					_systemReqActive = PowerSetRequest(_powerRequestHandle, PowerRequestType.PowerRequestSystemRequired);
				}
				if (!_execReqActive)
				{
					_execReqActive = PowerSetRequest(_powerRequestHandle, PowerRequestType.PowerRequestExecutionRequired);
				}
			}
		}
		catch
		{
		}
	}

	private static void ReleaseExecutionKeepAwakeLocked()
	{
		try
		{
			SetThreadExecutionState(ES_CONTINUOUS);
		}
		catch
		{
		}

		try
		{
			if (_powerRequestHandle != IntPtr.Zero && _powerRequestHandle != InvalidHandle)
			{
				if (_systemReqActive)
				{
					PowerClearRequest(_powerRequestHandle, PowerRequestType.PowerRequestSystemRequired);
					_systemReqActive = false;
				}
				if (_execReqActive)
				{
					PowerClearRequest(_powerRequestHandle, PowerRequestType.PowerRequestExecutionRequired);
					_execReqActive = false;
				}
				CloseHandle(_powerRequestHandle);
				_powerRequestHandle = IntPtr.Zero;
			}
		}
		catch
		{
		}
	}

	private static void ApplyLidDoNothingLocked()
	{
		try
		{
			string schemeGuid = GetActiveSchemeGuid();
			if (string.IsNullOrEmpty(schemeGuid))
			{
				return;
			}

			bool createdBackup = false;
			if (!File.Exists(BackupPath))
			{
				if (!TryReadLidIndexes(schemeGuid, out int acIdx, out int dcIdx))
				{
					return;
				}
				PowerLidBackup backup = new PowerLidBackup
				{
					SchemeGuid = schemeGuid,
					OriginalAcIndex = acIdx,
					OriginalDcIndex = dcIdx
				};
				File.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
				createdBackup = true;
			}

			if (!TryRunPowerCfg($"/setacvalueindex {schemeGuid} {SubButtonsGuid} {LidActionGuid} 0", out _) ||
				!TryRunPowerCfg($"/setdcvalueindex {schemeGuid} {SubButtonsGuid} {LidActionGuid} 0", out _) ||
				!TryRunPowerCfg($"/setactive {schemeGuid}", out _))
			{
				if (createdBackup && File.Exists(BackupPath))
				{
					try
					{
						File.Delete(BackupPath);
					}
					catch
					{
					}
				}
				return;
			}
			_lidOverrideApplied = true;
		}
		catch
		{
		}
	}

	private static void RestoreLidPolicyLocked()
	{
		try
		{
			if (!File.Exists(BackupPath))
			{
				_lidOverrideApplied = false;
				return;
			}

			PowerLidBackup backup = JsonSerializer.Deserialize<PowerLidBackup>(File.ReadAllText(BackupPath));
			if (backup != null && !string.IsNullOrEmpty(backup.SchemeGuid))
			{
				RunPowerCfg($"/setacvalueindex {backup.SchemeGuid} {SubButtonsGuid} {LidActionGuid} {backup.OriginalAcIndex}");
				RunPowerCfg($"/setdcvalueindex {backup.SchemeGuid} {SubButtonsGuid} {LidActionGuid} {backup.OriginalDcIndex}");
				RunPowerCfg($"/setactive {backup.SchemeGuid}");
			}

			try
			{
				File.Delete(BackupPath);
			}
			catch
			{
			}
			_lidOverrideApplied = false;
		}
		catch
		{
		}
	}

	private static string GetActiveSchemeGuid()
	{
		string output = RunPowerCfg("/getactivescheme");
		if (string.IsNullOrEmpty(output))
		{
			return null;
		}
		Match match = Regex.Match(output, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
		return match.Success ? match.Value : null;
	}

	private static bool TryReadLidIndexes(string schemeGuid, out int acIndex, out int dcIndex)
	{
		acIndex = 1;
		dcIndex = 1;
		string output = RunPowerCfg($"/qh {schemeGuid} {SubButtonsGuid} {LidActionGuid}");
		if (string.IsNullOrEmpty(output))
		{
			return false;
		}

		Match acMatch = Regex.Match(output, @"Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase);
		Match dcMatch = Regex.Match(output, @"Current DC Power Setting Index:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase);
		if (!acMatch.Success || !dcMatch.Success)
		{
			return false;
		}

		acIndex = Convert.ToInt32(acMatch.Groups[1].Value, 16);
		dcIndex = Convert.ToInt32(dcMatch.Groups[1].Value, 16);
		return true;
	}

	private static string RunPowerCfg(string arguments)
	{
		return TryRunPowerCfg(arguments, out string stdout) ? stdout : null;
	}

	private static bool TryRunPowerCfg(string arguments, out string stdout)
	{
		stdout = null;
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo("powercfg", arguments)
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				WindowStyle = ProcessWindowStyle.Hidden
			};
			using Process proc = Process.Start(psi);
			if (proc == null)
			{
				return false;
			}
			stdout = proc.StandardOutput.ReadToEnd();
			if (!proc.WaitForExit(3000))
			{
				return false;
			}
			return proc.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}
}
