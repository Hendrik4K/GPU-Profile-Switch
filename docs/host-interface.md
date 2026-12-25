# Host interface

Optional. A program that already manages the profiles itself can feed the key and do the switching. It then decides when switching is allowed, and the one-time setup is not needed. `src/Host.cs` contains both sides and compiles on its own; `tests/fake_streamdeck.py` contains a small host in Python.

Everything lives in the memory of the current Windows session (`Local\`): no files, no network. As in any such session, other programs of the same user can access it too.

| Name | Kind | Who creates it | Meaning |
|---|---|---|---|
| `Local\GpuProfileSwitch.Host` | shared memory, 512 bytes | host | state, see below |
| `….Slot` | shared memory, 16 bytes | host | int32 at 0: the chosen profile, the host sets it back to 0 |
| `….Request` | auto-reset event | host | a choice is waiting in `.Slot`. While this event exists, the plugin never switches on its own |
| `….Changed` | auto-reset event | host | set when something visible has changed |
| `….Visible` | auto-reset event | plugin | exists only while a key is on screen |

State (little endian):

| Offset | Type | Meaning |
|---|---|---|
| 0 | int32 | `0x48535047` ("GPSH") |
| 4 | int32 | counter, odd while the host is writing |
| 8 | int64 | .NET UTC ticks of the last write; older than 6 s counts as "no answer" |
| 16 | int32 | active profile 1–5, 0 = other values, -1 = not readable |
| 20 | int32 | saved profiles, bit 0 = profile 1 |
| 24 | int32 | boost profile, 0 = none |
| 32, 40 | double | clock in MHz and voltage in V, NaN = no reading |
| 48 | int32 + UTF-16 | why nothing can be switched (length in bytes, then up to 100 characters); empty = free |
| 256 | int32 + UTF-16 | why the last switch failed, empty = no error |

Write about once a second while `.Visible` exists. The plugin sends one request per finished choice and then waits up to 8 seconds for the active profile to change.
