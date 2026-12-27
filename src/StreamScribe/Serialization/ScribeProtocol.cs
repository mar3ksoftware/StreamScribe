namespace StreamScribe.Serialization;

/// <summary>
/// Peer-to-peer protocol compatibility built on wire-layout fingerprints.
/// </summary>
/// <remarks>
/// <para>
/// A layout fingerprint (<see cref="ScribeDebug.LayoutHash{T}"/>) covers everything that
/// affects the bytes on the wire. Two peers that exchange fingerprints before sending
/// data detect version skew immediately instead of misreading each other's packets:
/// any layout edit changes the fingerprint, so a mismatch always means "different
/// protocol", never a false alarm.
/// </para>
/// <para>
/// Suggested handshake: the connecting peer sends
/// <c>ScribeProtocol.Fingerprint&lt;T&gt;()</c> as the first message; the listener calls
/// <c>ScribeProtocol.EnsureCompatible&lt;T&gt;(remote)</c> and drops the connection on
/// <see cref="ScribeHandshakeException"/>. Keep the fingerprint constant per protocol
/// version and change it only by editing the model — exactly like bumping a version
/// number, except the compiler computes it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Listener side, once per connection:
/// ScribeProtocol.EnsureCompatible&lt;PlayerState&gt;(peer.Hello.Fingerprint);
/// // Throws ScribeHandshakeException when the peer speaks another version.
/// </code>
/// </example>
public static class ScribeProtocol
{
    /// <summary>
    /// Gets the wire-layout fingerprint of model <c>T</c> (see
    /// <see cref="ScribeDebug.LayoutHash{T}"/>). Exchange this value with the peer.
    /// </summary>
    /// <typeparam name="T">The protocol's root model type.</typeparam>
    /// <returns>16 lowercase hexadecimal characters.</returns>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static string Fingerprint<T>()
    {
        return ScribeDebug.LayoutHash<T>();
    }

    /// <summary>
    /// Verifies that a remote peer speaks the same protocol version as local model
    /// <c>T</c>.
    /// </summary>
    /// <typeparam name="T">The protocol's root model type.</typeparam>
    /// <param name="remoteFingerprint">The fingerprint the remote peer announced.</param>
    /// <exception cref="ArgumentNullException"><paramref name="remoteFingerprint"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeHandshakeException">The fingerprints differ — the peers speak different protocol versions.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static void EnsureCompatible<T>(string remoteFingerprint)
    {
        ArgumentNullException.ThrowIfNull(remoteFingerprint);
        var local = Fingerprint<T>();
        if (!string.Equals(local, remoteFingerprint, StringComparison.Ordinal))
        {
            throw new ScribeHandshakeException(
                $"Protocol mismatch for '{typeof(T).FullName}': local {local}, remote {remoteFingerprint}. " +
                "One peer runs a different model version; update both ends to the same protocol.",
                local,
                remoteFingerprint);
        }
    }
}
