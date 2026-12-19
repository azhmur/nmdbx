; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
NMDBX001 | nmdbx.Orm | Error | Entity type must be partial
NMDBX002 | nmdbx.Orm | Error | Entity has no primary key
NMDBX003 | nmdbx.Orm | Error | Entity has more than one primary key
NMDBX004 | nmdbx.Orm | Error | Primary key type is not supported
NMDBX005 | nmdbx.Orm | Error | Primary key with StoreInValue = true must be serialized
NMDBX006 | nmdbx.Orm | Error | Primary key is not readable
NMDBX007 | nmdbx.Orm | Error | Entity type must not be generic
NMDBX008 | nmdbx.Orm | Error | Map name must not be empty
NMDBX009 | nmdbx.Orm | Error | Primary key is not writable
NMDBX010 | nmdbx.Orm | Warning | Primary key is serialized though it's stored as the map key
NMDBX011 | nmdbx.Orm | Error | Indexed member is not readable
NMDBX012 | nmdbx.Orm | Error | Indexed member type is not supported
NMDBX013 | nmdbx.Orm | Error | Primary key can't be indexed
NMDBX014 | nmdbx.Orm | Error | Index map name is empty or not unique
NMDBX015 | nmdbx.Orm | Error | Indexed members have the same name
NMDBX016 | nmdbx.Orm | Error | Auto-incremented key must be an integer
NMDBX017 | nmdbx.Orm | Error | Auto-incremented key is not writable
NMDBX018 | nmdbx.Orm | Error | Auto-incremented entity must be a class
NMDBX019 | nmdbx.Orm | Error | Multi-map entity can't have an auto-incremented key
NMDBX020 | nmdbx.Orm | Error | Multi-map entity can't have indexes
NMDBX021 | nmdbx.Orm | Error | Multi-map entity can't be compressed
