using Jint;
using StreamScribe.Serialization;

namespace StreamScribe.Studio.Services;

/// <summary>
/// Runs a user JavaScript dissector script (Jint) over a payload and turns the
/// rows it reports into <see cref="ScribeInspectEntry"/> values for the decoded
/// pane (with the usual hex highlighting). Script contract — globals provided:
/// <c>bytes</c> (int array), <c>hex</c> (space-separated hex string) and
/// <c>length</c>; helpers to call per field:
/// <c>entry(path, offset, length, description, preview)</c> and
/// <c>marker(path, description)</c> (length 0 / negative ⇒ marker).
/// Example:
/// <code>
/// entry("magic", 0, 2, "UInt16 (Big)", bytes[0].toString(16));
/// entry("id", 2, 4, "Int32 (Little)", bytes[2] | (bytes[3] &lt;&lt; 8));
/// </code>
/// </summary>
public static class JsDissector
{
    /// <summary>Runs <paramref name="script"/> over <paramref name="payload"/> and returns the reported entries.</summary>
    public static List<ScribeInspectEntry> Run(string script, byte[] payload)
    {
        var entries = new List<ScribeInspectEntry>();
        var engine = new Engine();
        engine.SetValue("bytes", payload.Select(b => (int)b).ToArray());
        engine.SetValue("hex", string.Join(" ", payload.Select(b => b.ToString("X2"))));
        engine.SetValue("length", payload.Length);
        engine.SetValue("entry", new Action<string, double, double, string?, string?>((path, offset, length, description, preview) =>
        {
            var start = (int)Math.Clamp(Math.Round(offset), -1, payload.Length);
            var end = length <= 0
                ? start
                : (int)Math.Clamp(Math.Round(offset + length), start, payload.Length);
            entries.Add(new ScribeInspectEntry
            {
                Offset = length <= 0 ? -1 : start,
                EndOffset = length <= 0 ? -1 : end,
                Path = path ?? "",
                Description = description ?? "",
                Preview = preview,
                IsMarker = length <= 0,
            });
        }));
        engine.SetValue("marker", new Action<string, string?>((path, description) =>
        {
            entries.Add(new ScribeInspectEntry
            {
                Offset = -1,
                EndOffset = -1,
                Path = path ?? "",
                Description = description ?? "",
                Preview = null,
                IsMarker = true,
            });
        }));
        engine.Execute(script);
        return entries;
    }
}
