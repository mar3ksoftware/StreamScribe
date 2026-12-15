; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
SS1001 | StreamScribe.Serialization | Error | DuplicateOrder
SS1002 | StreamScribe.Serialization | Error | MixedBitGroup
SS1003 | StreamScribe.Serialization | Error | FieldAndIgnore
SS1004 | StreamScribe.Serialization | Error | OptionalNotTrailing
SS1005 | StreamScribe.Serialization | Error | NestedMissingAttribute
SS1006 | StreamScribe.Serialization | Error | UnsupportedModel
SS1007 | StreamScribe.Serialization | Error | BadCountFrom
SS1008 | StreamScribe.Serialization | Error | BadBitField
SS1009 | StreamScribe.Serialization | Warning | FieldWithoutSerializable
SS1010 | StreamScribe.Serialization | Info | MakePartial
SS1011 | StreamScribe.Serialization | Info | BaseMembersFallback
SS1012 | StreamScribe.Serialization | Error | InvalidMember
SS1013 | StreamScribe.Serialization | Error | BadCondition
SS1014 | StreamScribe.Serialization | Error | BaselineDrift
SS1015 | StreamScribe.Serialization | Error | InvalidUnionCase
SS1016 | StreamScribe.Serialization | Error | UnionRootMembers
