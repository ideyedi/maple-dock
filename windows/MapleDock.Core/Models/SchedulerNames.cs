namespace MapleDock.Core.Models;

/// <summary>
/// 일정 항목의 이름을 좁은 칸에 맞게 줄인다. "[일일 퀘스트] 아무개 돕기"처럼 같은 말머리를 단 항목이 묶음에 여럿이면
/// 말머리가 칸을 다 차지해 정작 다른 뒷부분이 잘린다. 어떤 말머리가 오는지는 문서에 없어 글자를 정해 두지 않고 되풀이되는지만 본다.
/// </summary>
public static class SchedulerNames
{
    /// <summary>묶음의 온 이름에서 보일 이름으로 가는 표. 줄이지 않은 이름은 그대로 들어 있다.</summary>
    public static IReadOnlyDictionary<string, string> Shorten(IEnumerable<string> names)
    {
        var all = names.ToList();
        var repeated = all.Select(name => Split(name).Prefix).OfType<string>()
            .GroupBy(prefix => prefix, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        var shown = all.Distinct(StringComparer.Ordinal).ToDictionary(
            name => name,
            // 말머리만 있는 이름은 떼면 빈칸이 되므로 둔다.
            name => Split(name) is { Prefix: { } prefix, Tail.Length: > 0 } split && repeated.Contains(prefix) ? split.Tail : name,
            StringComparer.Ordinal);
        // 말머리만 다른 항목은 떼면 같은 이름이 된다. 그런 것은 온 이름으로 둔다.
        foreach (var same in shown.GroupBy(pair => pair.Value, StringComparer.Ordinal).Where(group => group.Count() > 1).ToList())
        {
            foreach (var (name, _) in same) shown[name] = name;
        }
        return shown;
    }

    /// <summary>맨 앞의 대괄호 하나만 말머리로 본다. 없으면 Prefix 는 null.</summary>
    private static (string? Prefix, string Tail) Split(string name)
    {
        var trimmed = name.Trim();
        var end = trimmed.IndexOf(']');
        return trimmed.StartsWith('[') && end > 1 ? (trimmed[..(end + 1)], trimmed[(end + 1)..].TrimStart()) : (null, trimmed);
    }
}
