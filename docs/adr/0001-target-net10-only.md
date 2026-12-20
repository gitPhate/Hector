# Target net10.0 only

Every project, library and test, targets `net10.0` and nothing else, with versions managed centrally in `src/Directory.Packages.props` and shared properties in `src/Directory.Build.props`.

Hector previously multi-targeted `netstandard2.0`, `netstandard2.1`, `net6.0` and `net8.0` so it could run on .NET Framework. Supporting `netstandard2.0` meant PolySharp, TFM-conditional package versions, `#if` blocks across a dozen files and a dedicated `net48` test run. Hector has no consumers today, so dropping those frameworks breaks nobody, and `net6.0` and `net8.0` are out of support while `net10.0` is LTS until November 2028.

Considered: keeping `netstandard2.0` for .NET Framework reach. Rejected: the polyfill and conditional-package cost buys compatibility nobody uses. Revisiting means reintroducing a multi-target build, so treat this as hard to reverse.
