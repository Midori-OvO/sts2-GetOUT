using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace GetOUT;

/// <summary>客户端接受房主的踢人重载之前，确认存档就是当前这一局、只少了被踢的人。</summary>
internal static class PrepareValidator
{
	/// <returns>null 表示可以接受，否则是拒绝的原因。</returns>
	public static string? Check(GetOutPrepareMessage message, RunState? current, ulong localId, ulong hostId)
	{
		return current == null
			? "本机不在对局中"
			: Check(message, current.Players.Select(p => p.NetId), current.Rng.StringSeed, localId, hostId);
	}

	public static string? Check(GetOutPrepareMessage message, IEnumerable<ulong> currentPlayers, string currentSeed, ulong localId, ulong hostId)
	{
		SerializableRun? run = message.run;
		if (run?.Players == null || run.Acts == null || run.MapPointHistory == null || message.kicked == null || message.online == null)
		{
			return "消息内容不完整";
		}
		HashSet<ulong> remaining = run.Players.Select(p => p.NetId).ToHashSet();
		HashSet<ulong> kicked = message.kicked.ToHashSet();
		HashSet<ulong> online = message.online.ToHashSet();
		if (remaining.Count != run.Players.Count || kicked.Count != message.kicked.Count || online.Count != message.online.Count)
		{
			return "玩家重复";
		}
		if (kicked.Count == 0 || kicked.Overlaps(remaining) || !remaining.Union(kicked).ToHashSet().SetEquals(currentPlayers))
		{
			return "存档里的玩家和当前对局不一致";
		}
		if (!online.IsSubsetOf(remaining) || !online.Contains(localId) || !online.Contains(hostId))
		{
			return "在线玩家名单不对";
		}
		if (run.SerializableRng?.Seed != currentSeed)
		{
			return "存档不属于当前对局";
		}
		if (run.CurrentActIndex < 0 || run.CurrentActIndex >= run.Acts.Count)
		{
			return "存档的幕数无效";
		}
		return null;
	}
}
