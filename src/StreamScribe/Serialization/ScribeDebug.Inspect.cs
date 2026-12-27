using System.Globalization;
using System.Text;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
namespace StreamScribe.Serialization;

public static partial class ScribeDebug
{
    /// <summary>
    /// Decodes <paramref name="data"/> as <typeparamref name="T"/> and describes
    /// every member's byte span, encoding and decoded value, one line per member.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The output is an annotated hex-dump: each line shows the byte range
    /// (<c>start..end</c> in hex), the dotted member path, what was decoded and
    /// the raw bytes (lowercase hex, capped at 16 bytes per line). Absent trailing
    /// <c>Optional</c> members and skipped <c>When</c> members appear as
    /// <c>&lt;absent: ...&gt;</c> markers consuming zero bytes; truncated input
    /// ends the dump with a <c>&lt;truncated: ...&gt;</c> marker instead of
    /// throwing. Anything else invalid (bad model, unknown union tag, exceeded
    /// limits) throws exactly like the serializer.
    /// </para>
    /// <para>
    /// At most 20,000 lines are emitted; longer payloads (e.g. huge collections)
    /// end with a <c>&lt;... truncated: too many entries&gt;</c> marker.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The annotated type the bytes were written as.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static string Inspect<T>(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Inspect(typeof(T), (ReadOnlyMemory<byte>)data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <paramref name="type"/> and describes
    /// every member's byte span, encoding and decoded value. See
    /// <see cref="Inspect{T}(byte[])"/>.
    /// </summary>
    /// <param name="type">The annotated type the bytes were written as.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="data"/> is <c>null</c>.</exception>
    public static string Inspect(Type type, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Inspect(type, (ReadOnlyMemory<byte>)data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <typeparamref name="T"/> and describes
    /// every member's byte span, encoding and decoded value. See
    /// <see cref="Inspect{T}(byte[])"/>.
    /// </summary>
    /// <typeparam name="T">The annotated type the bytes were written as.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static string Inspect<T>(ReadOnlyMemory<byte> data)
    {
        return Inspect(typeof(T), data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <paramref name="type"/> and describes
    /// every member's byte span, encoding and decoded value. See
    /// <see cref="Inspect{T}(byte[])"/>.
    /// </summary>
    /// <param name="type">The annotated type the bytes were written as.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    public static string Inspect(Type type, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(type);
        return InspectCore(type, data, new List<ScribeInspectEntry>());
    }

    private static string InspectCore(Type type, ReadOnlyMemory<byte> data, List<ScribeInspectEntry> entries)
    {
        var label = type.FullName ?? type.Name;
        var plan = ScribeSerializer.GetPlan(type);
        using var stream = StreamBuilder.CreateImmutable(data);
        if (stream is not IStreamContext cursor)
        {
            throw new ScribeSerializationException(
                $"Cannot inspect '{label}': the stream does not expose positions.");
        }

        var walk = new InspectWalk(stream, cursor, data, ScribeSerializerOptions.Default);
        var incomplete = false;
        try
        {
            walk.Plan(plan, label, 0);
        }
        catch (EndOfStreamException ex)
        {
            walk.Marker(label, "truncated: " + ex.Message);
            incomplete = true;
        }
        catch (FormatException ex)
        {
            walk.Marker(label, "malformed: " + ex.Message);
            incomplete = true;
        }

        if (!incomplete && !walk.Capped && cursor.Remaining > 0)
        {
            walk.Line(cursor.Position, data.Length, label + ".<end>", "trailing " + cursor.Remaining + " byte(s) ignored", null);
        }

        entries.AddRange(walk.Entries);
        return walk.Output.ToString().TrimEnd('\n', '\r');
    }

    private const int MaxInspectLines = 20000;

    private const int MaxInspectHexBytes = 16;

    private const int MaxInspectPreviewChars = 48;
}
