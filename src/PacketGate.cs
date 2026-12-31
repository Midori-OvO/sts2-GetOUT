using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using STS2RitsuLib.Patching.Models;

namespace GetOUT;

/// <summary>
/// 在游戏反序列化之前检查本 mod 的数据包：方向、大小，以及包头里的发送者必须等于连接的真实身份
/// （原版直接采用包头里的发送者，客户端可以冒充别人）。游戏自己和其他 mod 的消息原样放行。
/// 新增消息类型时要登记到 FromHost / FromClient，否则不受检查。
/// </summary>
internal static class PacketGate
{
	// 1 字节消息 ID + 8 字节发送者
	private const int HeaderBytes = 9;

	private const int MaxSmallBytes = 64;

	private const int MaxPrepareBytes = 4 * 1024 * 1024;

	internal static readonly HashSet<Type> FromHost = new HashSet<Type>
	{
		typeof(GetOutPrepareMessage),
		typeof(GetOutGoMessage),
		typeof(GetOutAbortMessage),
		typeof(GetOutCompleteMessage),
		typeof(GetOutFailedMessage),
		typeof(GetOutLobbyKickMessage)
	};

	internal static readonly HashSet<Type> FromClient = new HashSet<Type>
	{
		typeof(GetOutReadyMessage),
		typeof(GetOutLoadedMessage),
		typeof(GetOutFailedMessage)
	};

	private static readonly HashSet<(ulong, Type)> Reported = new HashSet<(ulong, Type)>();

	/// <summary>核心补丁全部生效后才为 true。为 false 时（版本不支持等）不解析 Prepare 的内容。</summary>
	public static bool Active;

	/// <param name="host">本机是客户端时传房主 id，此时发送者还必须是房主。</param>
	public static bool Accept(ulong senderId, byte[] bytes, HashSet<Type> allowed, ulong? host = null)
	{
		if (bytes.Length == 0 || !MessageTypes.TryGetMessageType(bytes[0], out Type? type) || type == null
			|| (!FromHost.Contains(type) && !FromClient.Contains(type)))
		{
			return true;
		}
		string? problem = null;
		if (!allowed.Contains(type))
		{
			problem = "方向不对";
		}
		else if (bytes.Length < HeaderBytes || bytes.Length > (type == typeof(GetOutPrepareMessage) ? MaxPrepareBytes : MaxSmallBytes))
		{
			problem = $"大小异常（{bytes.Length} 字节）";
		}
		else if (BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(1)) != senderId || (host != null && host != senderId))
		{
			problem = "发送者与连接不符";
		}
		if (problem == null)
		{
			return true;
		}
		if (Reported.Add((senderId, type)))
		{
			MainFile.Logger.Warn($"丢弃来自 {senderId} 的 {type.Name}：{problem}");
		}
		return false;
	}
}

// 握手期间首字节不是消息 ID，必须先放行。

internal sealed class HostPacketPatch : IPatchMethod
{
	public static string PatchId => "host_packet";
	public static string Description => "房主检查本 mod 数据包的来源";

	public static ModPatchTarget[] GetTargets() => new[] { new ModPatchTarget(typeof(NetHostGameService), "OnPacketReceived") };

	public static bool Prefix(ulong senderId, byte[] packetBytes, HandshakeManager ____handshakeManager)
	{
		return ____handshakeManager.IsHandshaking(senderId) || PacketGate.Accept(senderId, packetBytes, PacketGate.FromClient);
	}
}

internal sealed class ClientPacketPatch : IPatchMethod
{
	public static string PatchId => "client_packet";
	public static string Description => "客户端检查本 mod 数据包的来源";

	public static ModPatchTarget[] GetTargets() => new[] { new ModPatchTarget(typeof(NetClientGameService), "OnPacketReceived") };

	public static bool Prefix(NetClientGameService __instance, ulong senderId, byte[] packetBytes, HandshakeManager ____handshakeManager)
	{
		if (__instance.NetClient == null)
		{
			return true;
		}
		ulong host = __instance.HostNetId;
		return ____handshakeManager.IsHandshaking(host) || PacketGate.Accept(senderId, packetBytes, PacketGate.FromHost, host);
	}
}
