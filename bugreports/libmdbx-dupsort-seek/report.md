# `MDBX_TO_*_GREATER_*` return the first multi-value instead of the found one (MDBX_DUPSORT)

## Summary

For `MDBX_DUPSORT` tables, `mdbx_cursor_get()` with the following operations returns `MDBX_SUCCESS` and positions
the cursor correctly, but `data` holds the **first multi-value of the key** instead of the value at the position:

- `MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL`
- `MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN`
- `MDBX_TO_PAIR_GREATER_OR_EQUAL`
- `MDBX_TO_PAIR_GREATER_THAN`

It happens when the requested value **is absent** and falls between two values of an existing key.
The returned data is silently wrong: there is no error, and `MDBX_GET_CURRENT` right afterwards gives the right pair.

On `master` this is the remaining part of a problem which is wider in v0.15.0, where an **existing** value is
affected too (also with `..._EQUAL` and `..._LESSER_OR_EQUAL`). `master` fixes only the exact-match branch.

## Example

The key `a` has the values 1, 3 and 5:

| Operation | Argument | Expected | Returned | `MDBX_GET_CURRENT` |
|---|---|---|---|---|
| `MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL` | `a`, 2 | `a`, 3 | `a`, **1** | `a`, 3 |
| `MDBX_TO_PAIR_GREATER_THAN` | `a`, 4 | `a`, 5 | `a`, **1** | `a`, 5 |

## Affected versions

`repro.c` makes 480 calls per table type and compares each one with a reference model.
The results are the same for `MDBX_DUPSORT` and `MDBX_DUPSORT | MDBX_DUPFIXED`.

| Sources (branch/tag of the repository) | `mdbx_version` commit | Wrong returned pair | Wrong cursor position |
|---|---|---|---|
| `master`, c21420f (v0.15.0-7-gc21420f) | 1b49774 | 12 of 480 | 0 |
| `stable`, 95728c7 (v0.14.4-43-g95728c7) | 8d1bcf9 | 30 of 480 | 0 |
| tag v0.15.0, a4e2f50 | 789861b | 30 of 480 | 0 |
| `master` with `fix.patch` | 1b49774 | 0 of 480 | 0 |

Tested on Windows 11 x64 with MSVC (`/O2 /DNDEBUG`), building the amalgamated `mdbx.c`. Not tested on other
platforms. The table in the test is small, so multi-values are stored in sub-pages; large nested trees of
multi-values were not tested.

## Reproducing

In a "x64 Native Tools Command Prompt", where `%SRC%` is a directory with the libmdbx sources:

```bat
cl /nologo /O2 /DNDEBUG /utf-8 /I%SRC% repro.c %SRC%\mdbx.c /Fe:repro.exe /link ntdll.lib advapi32.lib user32.lib
repro.exe
```

A likely equivalent for Linux (not tried):

```sh
cc -O2 -DNDEBUG -I"$SRC" repro.c "$SRC/mdbx.c" -lpthread -o repro && ./repro
```

The program creates `repro.mdbx` in the current directory, prints every mismatch, and exits with 1 if there are any.

Output for `master`, c21420f (the `MDBX_DUPFIXED` part is identical and omitted):

```
libmdbx 0.15.0, commit 1b4977460b24e3f259134c6689aa25d59d9fb030
table: a1 a3 a5 c2 e4 e6   ("a3" means key "a", value "3"; "-" means MDBX_NOTFOUND)

== table flags: MDBX_DUPSORT
operation                                   arg    expected returned MDBX_GET_CURRENT
MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL    a2     a3       a1       a3
MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL    a4     a5       a1       a5
MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL    e5     e6       e4       e6
MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN        a2     a3       a1       a3
MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN        a4     a5       a1       a5
MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN        e5     e6       e4       e6
MDBX_TO_PAIR_GREATER_OR_EQUAL               a2     a3       a1       a3
MDBX_TO_PAIR_GREATER_OR_EQUAL               a4     a5       a1       a5
MDBX_TO_PAIR_GREATER_OR_EQUAL               e5     e6       e4       e6
MDBX_TO_PAIR_GREATER_THAN                   a2     a3       a1       a3
MDBX_TO_PAIR_GREATER_THAN                   a4     a5       a1       a5
MDBX_TO_PAIR_GREATER_THAN                   e5     e6       e4       e6

checked 480 calls: wrong returned pair in 12, wrong cursor position in 0
```

## Cause

In `cursor_ops()`, both the `MDBX_TO_EXACT_KEY_VALUE_*` and the `MDBX_TO_PAIR_*` cases first seek the key, which
stores the first multi-value into `*data`, and then seek the value in the nested cursor:

```c
csr = cursor_seek(mx, &save_data, nullptr, MDBX_SET_RANGE);
rc = csr.err;
if (csr.exact) {
  ...
  *data = save_data;
  ...
```

The found value is written into `save_data`, but it is copied to `*data` only if `csr.exact`. After an inexact
but successful seek, the `..._GREATER_*` operations make no further move, so `*data` keeps the first multi-value.
The `..._LESSER_*` operations are not affected, because `inner_prev()` / `outer_prev()` overwrite `*data`.

## Suggested fix

Copy the value back after any successful nested seek, in both places (see `fix.patch`, made against `mdbx.c`
of `master` c21420f):

```c
csr = cursor_seek(mx, &save_data, nullptr, MDBX_SET_RANGE);
rc = csr.err;
if (rc == MDBX_SUCCESS)
  *data = save_data;
if (csr.exact) {
  ...
```

The C++ API methods `to_exact_key_value_greater_or_equal()`, `to_pair_greater_than()` and the like are based on
these operations, so they are expected to be affected too (not tested separately).

## Workaround

Call `mdbx_cursor_get(cursor, &key, &data, MDBX_GET_CURRENT)` after a successful operation.
