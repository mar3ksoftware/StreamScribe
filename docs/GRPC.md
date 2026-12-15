# Using StreamScribe with gRPC

gRPC already frames, compresses and routes messages, so StreamScribe's job is
only the payload encoding: Scribe bytes go inside a `bytes` field (or a
custom marshaller), never behind a second framing layer. Do not wrap gRPC
payloads in `ScribeFraming` — gRPC length-prefixes messages itself.

## Option A: `bytes` field (recommended)

```proto
service StateService {
  rpc PushState (StatePacket) returns (StateAck);
}

message StatePacket {
  bytes scribe = 1; // ScribeSerializer.Serialize(playerState)
}

message StateAck {
  string fingerprint = 1; // ScribeProtocol.Fingerprint<PlayerState>()
}
```

```csharp
// Client.
var packet = new StatePacket { Scribe = ByteString.CopyFrom(ScribeSerializer.Serialize(state)) };
var ack = await client.PushStateAsync(packet);

// Server.
var state = ScribeSerializer.Deserialize<PlayerState>(request.Scribe.ToByteArray());
ScribeProtocol.EnsureCompatible<PlayerState>(ack.Fingerprint); // fail fast on version skew
```

## Option B: custom marshaller (no proto wrapper)

`Grpc.Core.Marshallers.Create<T>` takes a `Func<T, byte[]>` serializer and a
`Func<byte[], T>` deserializer — both are one-liners over StreamScribe:

```csharp
static readonly Marshaller<PlayerState> PlayerStateMarshaller =
    Marshallers.Create<PlayerState>(
        state => ScribeSerializer.Serialize(state),
        data => ScribeSerializer.Deserialize<PlayerState>(data));

static readonly Method<PlayerState, StateAck> PushStateMethod =
    new(MethodType.Unary, "StateService", "PushState",
        PlayerStateMarshaller, StateAckMarshaller);
```

## Versioning and streaming

- **Version skew.** gRPC deserializes unknown fields silently, which hides
  protocol drift. Send `ScribeProtocol.Fingerprint<T>()` in the call metadata
  (e.g. `metadata.Add("scribe-fingerprint", fingerprint)`) and validate it
  with `ScribeProtocol.EnsureCompatible<T>(remote)` before touching the
  payload — a mismatch throws `ScribeHandshakeException` with both
  fingerprints instead of corrupt data.
- **Compatibility.** New readers parse old data via trailing `Optional`
  members; the `ScribeBaseline.txt` workflow (see the README) catches
  accidental breaks in CI before they reach a deployment.
- **Large snapshots.** For bulky payloads (world state, replays) put the data
  in one `byte[]` member behind `ScribeBrotliConverter` and stream the result;
  for high-frequency small packets skip compression — the `VarUInt32` framing
  is already compact.
