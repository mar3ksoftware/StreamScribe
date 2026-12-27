// Compatibility shims for the netstandard2.1 (Unity) build ONLY. This file
// lives in src/StreamScribe.Unity and is never compiled into the net9/10/11
// library; the main sources are untouched by it.
//
// It fills four gaps between netstandard2.1 and the modern BCL surface the
// library sources were written against:
//   1. System.Half (placeholder type so typeof(Half) sites compile; Half
//      members are not supported in the Unity build — the write/read branches
//      are compiled out with STREAMSCRIBE_NETSTANDARD21).
//   2. ArgumentNullException.ThrowIfNull / ArgumentException.
//      ThrowIfNullOrWhiteSpace (added in .NET 6). The shims subclass the BCL
//      exception types and live in the StreamScribe namespace, so enclosing-
//      namespace lookup resolves them ahead of the global usings inside
//      StreamScribe.* sources (the same mechanism by which the
//      StreamScribe.Stream namespace shadows System.IO.Stream).
//   3. CollectionsMarshal.AsSpan (added in .NET 8), shimmed in its own
//      System.Runtime.InteropServices namespace for the files that import it.
//   4. IsExternalInit + CallerArgumentExpressionAttribute polyfills so
//      records/init accessors and the shim signatures compile on
//      netstandard2.1.
//   5. ArgumentOutOfRangeException.ThrowIfNegative[OrZero] (.NET 6), shimmed
//      the same way as item 2.
//   6. Encoding.Latin1 (.NET 5) as ScribeEncodings.Latin1, and
//      Convert.ToHexString (.NET 5) as ScribeHex.ToHexString — call sites
//      select them under STREAMSCRIBE_NETSTANDARD21.
//   7. Stream.ReadExactlyAsync (.NET 7) as an extension in the
//      StreamScribe.Serialization namespace (ScribeFraming's home).
//   8. DynamicallyAccessedMembersAttribute / DynamicallyAccessedMemberTypes
//      trim annotations: netstandard2.1 ships them as internal-only, so the
//      fully-qualified [DynamicallyAccessedMembers(...)] sites in the shared
//      sources need this polyfill to compile (CS0122 otherwise).

namespace System
{
    /// <summary>
    /// Placeholder for <c>System.Half</c> (not part of netstandard2.1). Only
    /// referenced by <c>typeof(Half)</c> comparisons in the shared sources;
    /// never instantiated — Half-typed members are unsupported in the Unity
    /// build (use <see cref="float"/>/<see cref="double"/> instead).
    /// </summary>
    internal struct Half
    {
        internal ushort _bits;
    }
}

namespace System.Runtime.CompilerServices
{
    /// <summary>Polyfill so C# 9 <c>init</c> accessors and records compile on netstandard2.1.</summary>
    internal static class IsExternalInit
    {
    }

    /// <summary>Polyfill so <c>[CallerArgumentExpression]</c> is available on netstandard2.1.</summary>
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
    internal sealed class CallerArgumentExpressionAttribute : Attribute
    {
        internal CallerArgumentExpressionAttribute(string parameterName)
        {
            ParameterName = parameterName;
        }

        internal string ParameterName { get; }
    }
}

namespace System.Runtime.InteropServices
{
    /// <summary>
    /// Minimal <c>CollectionsMarshal.AsSpan(List&lt;T&gt;)</c> for netstandard2.1:
    /// returns a span over the list's internal array when accessible (the BCL
    /// behavior), otherwise a span over a copy (all library call sites are
    /// write-side reads, so a copy is observationally identical).
    /// </summary>
    internal static class CollectionsMarshal
    {
        internal static ReadOnlySpan<T> AsSpan<T>(List<T> list)
        {
            var items = ItemsField<T>.Field?.GetValue(list) as T[];
            if (items != null)
            {
                return new ReadOnlySpan<T>(items, 0, list.Count);
            }

            return new ReadOnlySpan<T>(list.ToArray());
        }

        private static class ItemsField<T>
        {
            internal static readonly Reflection.FieldInfo? Field =
                typeof(List<T>).GetField("_items", Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic);
        }
    }
}

namespace StreamScribe
{
    /// <summary>
    /// Shadows <c>System.ArgumentNullException</c> inside StreamScribe
    /// sources for the netstandard2.1 build and adds the .NET 6
    /// <c>ThrowIfNull</c> helper with identical semantics (including the
    /// caller-expression parameter name). Thrown instances derive from the
    /// BCL type, so <c>catch (ArgumentNullException)</c> in consumer code
    /// keeps working.
    /// </summary>
    internal class ArgumentNullException : global::System.ArgumentNullException
    {
        internal ArgumentNullException()
            : base()
        {
        }

        internal ArgumentNullException(string? paramName)
            : base(paramName)
        {
        }

        internal ArgumentNullException(string? message, Exception? innerException)
            : base(message, innerException)
        {
        }

        internal static void ThrowIfNull(
            [global::System.Diagnostics.CodeAnalysis.NotNull] object? argument,
            [global::System.Runtime.CompilerServices.CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (argument is null)
            {
                throw new global::System.ArgumentNullException(paramName);
            }
        }
    }

    /// <summary>
    /// Shadows <c>System.ArgumentException</c> inside StreamScribe sources
    /// for the netstandard2.1 build and adds the .NET 6
    /// <c>ThrowIfNullOrWhiteSpace</c> helper with identical semantics.
    /// </summary>
    internal class ArgumentException : global::System.ArgumentException
    {
        internal ArgumentException()
            : base()
        {
        }

        internal ArgumentException(string? message)
            : base(message)
        {
        }

        internal ArgumentException(string? message, string? paramName)
            : base(message, paramName)
        {
        }

        internal ArgumentException(string? message, Exception? innerException)
            : base(message, innerException)
        {
        }

        internal ArgumentException(string? message, string? paramName, Exception? innerException)
            : base(message, paramName, innerException)
        {
        }

        internal static void ThrowIfNullOrWhiteSpace(
            string? argument,
            [global::System.Runtime.CompilerServices.CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (string.IsNullOrWhiteSpace(argument))
            {
                throw new global::System.ArgumentException("Argument cannot be null or white space.", paramName);
            }
        }
    }

    /// <summary>
    /// Shadows <c>System.ArgumentOutOfRangeException</c> inside StreamScribe
    /// sources for the netstandard2.1 build and adds the .NET 6
    /// <c>ThrowIfNegative</c>/<c>ThrowIfNegativeOrZero</c> helpers with identical
    /// semantics. Thrown instances derive from the BCL type.
    /// </summary>
    internal class ArgumentOutOfRangeException : global::System.ArgumentOutOfRangeException
    {
        internal ArgumentOutOfRangeException()
            : base()
        {
        }

        internal ArgumentOutOfRangeException(string? paramName)
            : base(paramName)
        {
        }

        internal ArgumentOutOfRangeException(string? paramName, string? message)
            : base(paramName, message)
        {
        }

        internal ArgumentOutOfRangeException(string? paramName, object? actualValue, string? message)
            : base(paramName, actualValue, message)
        {
        }

        internal static void ThrowIfNegative(
            int value,
            [global::System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? paramName = null)
        {
            if (value < 0)
            {
                throw new global::System.ArgumentOutOfRangeException(paramName, value, "Value must not be negative.");
            }
        }

        internal static void ThrowIfNegativeOrZero(
            int value,
            [global::System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? paramName = null)
        {
            if (value <= 0)
            {
                throw new global::System.ArgumentOutOfRangeException(paramName, value, "Value must be positive.");
            }
        }
    }

    /// <summary>
    /// Encodings that modern BCLs provide as properties but netstandard2.1 does
    /// not (<c>Encoding.Latin1</c> arrived in .NET 5). ISO-8859-1 is one of the
    /// encodings every .NET runtime supports without a provider.
    /// </summary>
    internal static class ScribeEncodings
    {
        internal static readonly global::System.Text.Encoding Latin1 =
            global::System.Text.Encoding.GetEncoding("iso-8859-1");
    }

    /// <summary>
    /// <c>Convert.ToHexString</c> equivalent for netstandard2.1 (the BCL method
    /// arrived in .NET 5): uppercase hex, no separators.
    /// </summary>
    internal static class ScribeHex
    {
        internal static string ToHexString(global::System.ReadOnlySpan<byte> bytes)
        {
            if (bytes.IsEmpty)
            {
                return string.Empty;
            }

            const string digits = "0123456789ABCDEF";
            var chars = new char[bytes.Length * 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = digits[bytes[i] >> 4];
                chars[(i * 2) + 1] = digits[bytes[i] & 0xF];
            }

            return new string(chars);
        }
    }
}

namespace StreamScribe.Serialization
{
    /// <summary>
    /// <c>Stream.ReadExactlyAsync</c> equivalent for netstandard2.1 (the BCL
    /// method arrived in .NET 7): reads until the buffer is full, throwing
    /// <see cref="global::System.IO.EndOfStreamException"/> when the stream ends first.
    /// </summary>
    internal static class StreamReadExactlyShim
    {
        internal static async global::System.Threading.Tasks.Task ReadExactlyAsync(
            this global::System.IO.Stream stream,
            global::System.Memory<byte> buffer,
            global::System.Threading.CancellationToken cancellationToken)
        {
            while (buffer.Length > 0)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new global::System.IO.EndOfStreamException("Stream ended before the requested bytes were read.");
                }

                buffer = buffer.Slice(read);
            }
        }
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    /// <summary>
    /// Polyfill for the netstandard2.1 build: the framework ships
    /// <c>DynamicallyAccessedMembersAttribute</c> as internal-only there, so
    /// the trim annotations in the shared sources cannot bind to it. This
    /// internal copy carries the same meaning for the compilers/trimmers
    /// that read the netstandard2.1 asset's annotations.
    /// </summary>
    [AttributeUsage(
        AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface |
        AttributeTargets.Method | AttributeTargets.ReturnValue | AttributeTargets.Field |
        AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.GenericParameter,
        AllowMultiple = false, Inherited = false)]
    internal sealed class DynamicallyAccessedMembersAttribute : Attribute
    {
        internal DynamicallyAccessedMembersAttribute(DynamicallyAccessedMemberTypes memberTypes)
        {
            MemberTypes = memberTypes;
        }

        internal DynamicallyAccessedMemberTypes MemberTypes { get; }
    }

    /// <summary>Polyfill companion enum for <see cref="DynamicallyAccessedMembersAttribute"/> (values match the BCL).</summary>
    [Flags]
    internal enum DynamicallyAccessedMemberTypes
    {
        None = 0,
        PublicParameterlessConstructor = 1 << 0,
        PublicConstructors = 1 << 1,
        NonPublicConstructors = 1 << 2,
        PublicMethods = 1 << 3,
        NonPublicMethods = 1 << 4,
        PublicProperties = 1 << 5,
        NonPublicProperties = 1 << 6,
        PublicFields = 1 << 7,
        NonPublicFields = 1 << 8,
        All = (1 << 9) - 1,
    }
}
