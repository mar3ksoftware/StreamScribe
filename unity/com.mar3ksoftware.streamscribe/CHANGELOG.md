# Changelog

## 3.2.0

- Initial Unity package: `netstandard2.1` build of the StreamScribe library
  (`src/StreamScribe.Unity` in the repository) shipped as a precompiled DLL
  under `Plugins/`. Reflection backend (Unity does not run source
  generators); Pipelines framing, the Brotli converter and `Half` members
  are not available in this build — see the package README.
