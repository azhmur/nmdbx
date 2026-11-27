/*
 * Reproducer: mdbx_cursor_get() with MDBX_TO_EXACT_KEY_VALUE_* and MDBX_TO_PAIR_*
 * returns a wrong `data` for MDBX_DUPSORT tables, while the cursor is positioned correctly.
 *
 * Every operation is checked for many key/value arguments against a straightforward reference model.
 * Both the returned pair and the pair reported by MDBX_GET_CURRENT right afterwards are compared.
 *
 * Exit code: 0 if everything matches, 1 if there are mismatches, 2 on an unexpected error.
 */
#include "mdbx.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define CHECK(expr)                                                                                                    \
  do {                                                                                                                 \
    int err_ = (expr);                                                                                                 \
    if (err_ != MDBX_SUCCESS) {                                                                                        \
      fprintf(stderr, "line %d: %s -> %d %s\n", __LINE__, #expr, err_, mdbx_strerror(err_));                           \
      exit(2);                                                                                                         \
    }                                                                                                                  \
  } while (0)

/* The content of the table, sorted by keys and then by values.
 * The key "a" has several values, the key "c" has a single one, the key "e" has several again. */
static const char *const pairs[] = {"a1", "a3", "a5", "c2", "e4", "e6"};
#define PAIRS ((int)(sizeof(pairs) / sizeof(pairs[0])))

/* A value is stored as its digit repeated VALUE_LENGTH times, since DUPFIXED rejects single-byte values. */
#define VALUE_LENGTH 4

enum relation { LT, LE, EQ, GE, GT };

static const struct {
  MDBX_cursor_op op;
  const char *name;
  int exact_key; /* 1 for MDBX_TO_EXACT_KEY_VALUE_*, 0 for MDBX_TO_PAIR_* */
  enum relation relation;
} ops[] = {
#define OP(op, exact_key, relation) {op, #op, exact_key, relation}
    OP(MDBX_TO_EXACT_KEY_VALUE_LESSER_THAN, 1, LT),
    OP(MDBX_TO_EXACT_KEY_VALUE_LESSER_OR_EQUAL, 1, LE),
    OP(MDBX_TO_EXACT_KEY_VALUE_EQUAL, 1, EQ),
    OP(MDBX_TO_EXACT_KEY_VALUE_GREATER_OR_EQUAL, 1, GE),
    OP(MDBX_TO_EXACT_KEY_VALUE_GREATER_THAN, 1, GT),
    OP(MDBX_TO_PAIR_LESSER_THAN, 0, LT),
    OP(MDBX_TO_PAIR_LESSER_OR_EQUAL, 0, LE),
    OP(MDBX_TO_PAIR_EQUAL, 0, EQ),
    OP(MDBX_TO_PAIR_GREATER_OR_EQUAL, 0, GE),
    OP(MDBX_TO_PAIR_GREATER_THAN, 0, GT),
};

/* Returns the expected pair, or NULL for MDBX_NOTFOUND. */
static const char *expected(int exact_key, enum relation relation, const char *needle) {
  const char *result = NULL;
  for (int i = 0; i < PAIRS; ++i) {
    if (exact_key && pairs[i][0] != needle[0])
      continue;
    const int cmp = strcmp(pairs[i], needle);
    const int match = (relation == LT)   ? cmp < 0
                      : (relation == LE) ? cmp <= 0
                      : (relation == EQ) ? cmp == 0
                      : (relation == GE) ? cmp >= 0
                                         : cmp > 0;
    if (match) {
      result = pairs[i];
      if (relation != LT && relation != LE)
        break; /* the first match; for LT and LE the last one is needed */
    }
  }
  return result;
}

static void format(char *buffer, int err, const MDBX_val *key, const MDBX_val *data) {
  if (err == MDBX_NOTFOUND)
    strcpy(buffer, "-");
  else if (err != MDBX_SUCCESS && err != MDBX_RESULT_TRUE)
    sprintf(buffer, "error %d", err);
  else
    sprintf(buffer, "%.*s%.1s", (int)key->iov_len, (const char *)key->iov_base, (const char *)data->iov_base);
}

/* Checks all the operations for a table with the given flags, returns the number of mismatches. */
static int check(const char *table_name, MDBX_db_flags_t flags) {
  const char *path = "repro.mdbx";
  MDBX_env *env;
  MDBX_txn *txn;
  MDBX_cursor *cursor;
  MDBX_dbi dbi;

  int err = mdbx_env_delete(path, MDBX_ENV_JUST_DELETE);
  if (err != MDBX_SUCCESS && err != MDBX_RESULT_TRUE)
    CHECK(err);

  CHECK(mdbx_env_create(&env));
  CHECK(mdbx_env_set_option(env, MDBX_opt_max_db, 1));
  CHECK(mdbx_env_open(env, path, MDBX_NOSUBDIR, 0644));

  CHECK(mdbx_txn_begin(env, NULL, MDBX_TXN_READWRITE, &txn));
  CHECK(mdbx_dbi_open(txn, "dups", MDBX_CREATE | flags, &dbi));
  for (int i = 0; i < PAIRS; ++i) {
    MDBX_val key = {(void *)pairs[i], 1};
    char value[VALUE_LENGTH];
    memset(value, pairs[i][1], sizeof(value));
    MDBX_val data = {value, sizeof(value)};
    CHECK(mdbx_put(txn, dbi, &key, &data, MDBX_UPSERT));
  }
  CHECK(mdbx_txn_commit(txn));

  CHECK(mdbx_txn_begin(env, NULL, MDBX_TXN_RDONLY, &txn));
  CHECK(mdbx_cursor_open(txn, dbi, &cursor));

  printf("\n== table flags: %s\n", table_name);
  printf("%-43s %-6s %-8s %-8s %s\n", "operation", "arg", "expected", "returned", "MDBX_GET_CURRENT");

  int total = 0, wrong_data = 0, wrong_position = 0;
  for (int o = 0; o < (int)(sizeof(ops) / sizeof(ops[0])); ++o) {
    for (char k = 'a'; k <= 'f'; ++k) {
      for (char v = '0'; v <= '7'; ++v) {
        const char needle[3] = {k, v, 0};
        MDBX_val key = {(void *)needle, 1};
        char value[VALUE_LENGTH];
        memset(value, v, sizeof(value));
        MDBX_val data = {value, sizeof(value)};

        char want[32], got[32], current[32] = "-";
        const char *e = expected(ops[o].exact_key, ops[o].relation, needle);
        strcpy(want, e ? e : "-");

        err = mdbx_cursor_get(cursor, &key, &data, ops[o].op);
        format(got, err, &key, &data);
        if (err == MDBX_SUCCESS || err == MDBX_RESULT_TRUE) {
          MDBX_val ck, cv;
          err = mdbx_cursor_get(cursor, &ck, &cv, MDBX_GET_CURRENT);
          format(current, err, &ck, &cv);
        }

        ++total;
        const int bad_data = strcmp(want, got) != 0;
        const int bad_position = e && strcmp(want, current) != 0;
        wrong_data += bad_data;
        wrong_position += bad_position;
        if (bad_data || bad_position)
          printf("%-43s %-6s %-8s %-8s %s\n", ops[o].name, needle, want, got, current);
      }
    }
  }

  printf("\nchecked %d calls: wrong returned pair in %d, wrong cursor position in %d\n", total, wrong_data,
         wrong_position);

  mdbx_cursor_close(cursor);
  mdbx_txn_abort(txn);
  CHECK(mdbx_env_close(env));
  return wrong_data + wrong_position;
}

int main(void) {
  static const struct {
    const char *name;
    MDBX_db_flags_t flags;
  } tables[] = {{"MDBX_DUPSORT", MDBX_DUPSORT}, {"MDBX_DUPSORT | MDBX_DUPFIXED", MDBX_DUPSORT | MDBX_DUPFIXED}};

  printf("libmdbx %u.%u.%u, commit %s\n", mdbx_version.major, mdbx_version.minor, mdbx_version.patch,
         mdbx_version.git.commit);
  printf("table:");
  for (int i = 0; i < PAIRS; ++i)
    printf(" %s", pairs[i]);
  printf("   (\"a3\" means key \"a\", value \"3\"; \"-\" means MDBX_NOTFOUND)\n");

  int mismatches = 0;
  for (int i = 0; i < (int)(sizeof(tables) / sizeof(tables[0])); ++i)
    mismatches += check(tables[i].name, tables[i].flags);
  return mismatches ? 1 : 0;
}
