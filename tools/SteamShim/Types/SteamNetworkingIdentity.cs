using System;
using System.Runtime.InteropServices;

namespace Steamworks;

/// <summary>Steamworks.NET's identity, managed: only a SteamID (PEAK passes its own one to GetAuthSessionTicket)</summary>
[Serializable]
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SteamNetworkingIdentity : IEquatable<SteamNetworkingIdentity>
{
	public ESteamNetworkingIdentityType m_eType;

	private ulong m_steamID64;

	public void Clear()
	{
		m_eType = ESteamNetworkingIdentityType.k_ESteamNetworkingIdentityType_Invalid;
		m_steamID64 = 0;
	}

	public bool IsInvalid() => m_eType == ESteamNetworkingIdentityType.k_ESteamNetworkingIdentityType_Invalid;

	public void SetSteamID(CSteamID steamID) => SetSteamID64((ulong)steamID);

	public CSteamID GetSteamID() => (CSteamID)GetSteamID64();

	public void SetSteamID64(ulong steamID)
	{
		m_eType = ESteamNetworkingIdentityType.k_ESteamNetworkingIdentityType_SteamID;
		m_steamID64 = steamID;
	}

	public ulong GetSteamID64() =>
		m_eType == ESteamNetworkingIdentityType.k_ESteamNetworkingIdentityType_SteamID ? m_steamID64 : 0;

	public bool IsEqualTo(SteamNetworkingIdentity x) => Equals(x);

	public bool Equals(SteamNetworkingIdentity other) => m_eType == other.m_eType && m_steamID64 == other.m_steamID64;

	public override bool Equals(object obj) => obj is SteamNetworkingIdentity other && Equals(other);

	public override int GetHashCode() => HashCode.Combine(m_eType, m_steamID64);

	public override string ToString() => $"steamid:{m_steamID64}";
}
