# Plugins — drop StreamScribe.dll here

Build the netstandard2.1 DLL from the StreamScribe repository root:

```sh
dotnet build src/StreamScribe.Unity -c Release
# then copy the output here:
#   src/StreamScribe.Unity/bin/Release/netstandard2.1/StreamScribe.dll
```

The resulting `StreamScribe.dll` is referenced automatically by Unity
(leave its import settings at the defaults on first import). Rebuild and
re-copy whenever the library sources change. See the package README for
what the Unity build includes/excludes.
