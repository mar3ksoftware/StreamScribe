# Compat230 — wire-compatibility check against published 2.3.0

`Program.cs` decodes the frozen G1 golden bytes through StreamScribe and
re-encodes them. The ordered wire format must be byte-stable across
versions, so both runs below must print identical output (`COMPAT OK`).

1. Against the published package (default in `Compat230.csproj`):

   ```sh
   dotnet run -c Release --project samples/Compat230
   ```

2. Against your local build: replace the `PackageReference` for
   `StreamScribe` 2.3.0 in `Compat230.csproj` with

   ```xml
   <ProjectReference Include="..\..\src\StreamScribe\StreamScribe.csproj" />
   ```

   and run the same command again.

This sample is intentionally not part of `StreamScribe.sln`, so normal
solution builds never need network access to restore the 2.3.0 package.
