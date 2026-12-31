; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
RCF0001 | Configuration | Error | A [Configuration] property, or a type it is in, is not partial, or it is more than a getter
RCF0002 | Configuration | Error | A [Configuration] path is not a page and a setting, or its Key not a section and a setting
RCF0003 | Configuration | Error | A [Configuration] property is of a type no setting is
RCF0004 | Configuration | Error | What a [Configuration] says of its setting does not fit the setting's type
RCF0005 | Configuration | Error | Two [Configuration] properties say different things of one setting
RCF0006 | Configuration | Error | A class with a [Configuration] property has no Configuration to read it from
RCF0007 | Configuration | Error | A setting several properties read is given no Key, or two settings have one Key
RCF0008 | Configuration | Error | A [SettingsGroup] record is not partial, is generic, or has a setting of a type no setting is
RCF0009 | Configuration | Error | A [ConfigurationCategory] is placed twice, opened from itself, dresses a layout's place, or shares a ModTab
RCF0010 | Configuration | Error | A [ConfigurationRow] is not a category and a name, is on no class that makes rows, or is placed twice
RCF0011 | Configuration | Error | A [SettingRows] is on no class that makes rows, names no setting or a layout it has no place in, or makes a setting's rows another does
