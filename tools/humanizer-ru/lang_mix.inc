/* Mixed-language chat (BF1-Bots-Extra, tools/humanizer-ru): who speaks which language, and the lines
   that are not Russian. Included by chat_director.inc. */

enum { LANG_RU = 0, LANG_US, LANG_GB, LANG_DE, LANG_FR, LANG_PL, LANG_ES, LANG_IT };
static uint8_t bot_lang_of_name(const char *name);   /* proxy.c, next to the bot names */

enum { WORLD_ROW_CAP = 1200, WORLD_CHAIN_CAP = 64, WORLD_TEXT = 96 };
typedef struct { uint8_t cat, lang; char text[WORLD_TEXT]; } WorldRow;
typedef struct { char line[4][WORLD_TEXT]; uint8_t count, used; } WorldChain;
static WorldRow world_rows[WORLD_ROW_CAP];
static unsigned world_row_count;
static WorldChain world_chains[WORLD_CHAIN_CAP];
static unsigned world_chain_count;
static uint8_t chat_next_lock;      /* for lines being queued: 1 = a Russian bot says it, 2 = a foreign one */
static uint8_t chat_speaker_lock;   /* the same for the line being sent */
static char chat_flag_letter = 'a';

static int world_lang_code(const char *s) {
  if (!_stricmp(s, "EN")) return LANG_US;
  if (!_stricmp(s, "DE")) return LANG_DE;
  if (!_stricmp(s, "FR")) return LANG_FR;
  if (!_stricmp(s, "PL")) return LANG_PL;
  if (!_stricmp(s, "ES")) return LANG_ES;
  if (!_stricmp(s, "IT")) return LANG_IT;
  return -1;
}

/* bf1bot_chat_world.txt: "CATEGORY | LANG | text" and "CHAIN | EN | line | line | line | line" */
static void world_load(const WCHAR *corpus_path) {
  world_row_count = 0;
  world_chain_count = 0;
  WCHAR path[PATH_CAP];
  wcsncpy(path, corpus_path, PATH_CAP - 1);
  path[PATH_CAP - 1] = 0;
  WCHAR *tail = wcsstr(path, L"bf1bot_chat_corpus.txt");
  if (!tail) return;
  wcscpy(tail, L"bf1bot_chat_world.txt");
  FILE *f = _wfopen(path, L"rb");
  if (!f) return;
  char line[512];
  while (fgets(line, sizeof(line), f)) {
    char *part[6];
    unsigned parts = 0;
    for (char *s = line; s && parts < 6; ) {
      char *bar = strchr(s, '|');
      if (bar) *bar++ = 0;
      s += strspn(s, " \t");
      trim(s);
      part[parts++] = s;
      s = bar;
    }
    if (parts < 3 || part[0][0] == '#') continue;
    int lang = world_lang_code(part[1]);
    if (lang < 0) continue;
    if (!_stricmp(part[0], "CHAIN")) {
      if (world_chain_count >= WORLD_CHAIN_CAP) continue;
      WorldChain *c = &world_chains[world_chain_count++];
      c->count = 0;
      c->used = 0;
      for (unsigned i = 2; i < parts && c->count < 4; ++i) {
        if (part[i][0]) snprintf(c->line[c->count++], WORLD_TEXT, "%.95s", part[i]);
      }
    } else {
      int cat = chat_parse_category(part[0]);
      if (cat < 0 || !part[2][0] || world_row_count >= WORLD_ROW_CAP) continue;
      WorldRow *r = &world_rows[world_row_count++];
      r->cat = (uint8_t)cat;
      r->lang = (uint8_t)lang;
      snprintf(r->text, WORLD_TEXT, "%.95s", part[2]);
    }
  }
  fclose(f);
}

static bool world_pick(uint8_t cat, uint8_t lang, char *out, size_t cap) {
  for (int pass = 0; pass < 2; ++pass) {
    unsigned n = 0;
    for (unsigned i = 0; i < world_row_count; ++i) {
      if (world_rows[i].cat == cat && world_rows[i].lang == lang &&
          (pass || !chat_was_recent_hash(chat_hash_str(world_rows[i].text)))) ++n;
    }
    if (!n) continue;
    unsigned k = chat_rand_u32() % n;
    for (unsigned i = 0; i < world_row_count; ++i) {
      if (world_rows[i].cat == cat && world_rows[i].lang == lang &&
          (pass || !chat_was_recent_hash(chat_hash_str(world_rows[i].text))) && k-- == 0) {
        snprintf(out, cap, "%s", world_rows[i].text);
        chat_remember_hash(chat_hash_str(world_rows[i].text));
        return true;
      }
    }
  }
  return false;
}

/* Rewrites a queued Russian line in the language of the bot that is about to say it. */
static void world_translate(uint8_t cat, const char *speaker, char *text, size_t cap) {
  uint8_t lang = bot_lang_of_name(speaker);
  if (lang == LANG_RU || !world_row_count) return;
  char raw[WORLD_TEXT];
  bool own = lang >= LANG_DE && chat_rand_u32() % 100u < 55u && world_pick(cat, lang, raw, sizeof(raw));
  if (!own && !world_pick(cat, LANG_US, raw, sizeof(raw))) return;
  const char *pct = strstr(raw, "%c");
  if (pct) snprintf(text, cap, "%.*s%c%s", (int)(pct - raw), raw, chat_flag_letter, pct + 2);
  else snprintf(text, cap, "%s", raw);
}

static bool world_speaker_ok(Addr player) {
  if (!chat_speaker_lock || !world_row_count) return true;
  char name[64] = {0};
  chat_read_player_name(player, name, sizeof(name));
  bool russian = bot_lang_of_name(name) == LANG_RU;
  return chat_speaker_lock == 1 ? russian : !russian;
}
