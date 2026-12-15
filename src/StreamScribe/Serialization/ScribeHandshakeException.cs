namespace StreamScribe.Serialization;

/// <summary>
/// The exception thrown when two peers disagree about the wire protocol: the remote
/// layout fingerprint does not match the local model's fingerprint.
/// </summary>
/// <remarks>
/// <para>
/// This is a separate hierarchy from <see cref="ScribeSerializationException"/> on
/// purpose: a handshake failure means the peers speak different protocol versions
/// and no deserialization was attempted, while a serialization exception means the
/// bytes themselves were invalid. Catch this type where connections are established
/// (see <see cref="ScribeProtocol"/>).
/// </para>
/// </remarks>
public sealed class ScribeHandshakeException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeHandshakeException"/> class.
    /// </summary>
    /// <param name="message">The message describing the mismatch.</param>
    /// <param name="localFingerprint">The local model's layout fingerprint.</param>
    /// <param name="remoteFingerprint">The fingerprint the remote peer announced.</param>
    public ScribeHandshakeException(string message, string localFingerprint, string remoteFingerprint)
        : base(message)
    {
        LocalFingerprint = localFingerprint;
        RemoteFingerprint = remoteFingerprint;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeHandshakeException"/> class
    /// with the specified error message and inner exception.
    /// </summary>
    /// <param name="message">The message describing the mismatch.</param>
    /// <param name="localFingerprint">The local model's layout fingerprint.</param>
    /// <param name="remoteFingerprint">The fingerprint the remote peer announced.</param>
    /// <param name="innerException">The exception that caused this failure.</param>
    public ScribeHandshakeException(
        string message,
        string localFingerprint,
        string remoteFingerprint,
        Exception innerException)
        : base(message, innerException)
    {
        LocalFingerprint = localFingerprint;
        RemoteFingerprint = remoteFingerprint;
    }

    /// <summary>
    /// Gets the local model's layout fingerprint (see <see cref="ScribeDebug.LayoutHash{T}"/>).
    /// </summary>
    public string LocalFingerprint { get; }

    /// <summary>
    /// Gets the fingerprint the remote peer announced.
    /// </summary>
    public string RemoteFingerprint { get; }
}
