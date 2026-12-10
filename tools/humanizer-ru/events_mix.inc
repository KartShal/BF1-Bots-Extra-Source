/* Chat about what happens in the match (BF1-Bots-Extra, tools/humanizer-ru): a captured flag, a tank or
   plane destroyed with its crew, a behemoth on the field. Included by chat_director.inc. */

static void world_schedule_flag(uint8_t cat, char letter, uint8_t team, ULONGLONG now) {
  uint8_t ch = CHAT_CH_TEAM;
  char raw[128] = {0}, line[128] = {0};
  if (!chat_pick_line(cat, &ch, raw, sizeof(raw))) return;
  const char *pct = strstr(raw, "%c");
  if (pct) snprintf(line, sizeof(line), "%.*s%c%s", (int)(pct - raw), raw, letter, pct + 2);
  else snprintf(line, sizeof(line), "%s", raw);
  chat_flag_letter = letter;
  chat_schedule_locked(cat, CHAT_CH_TEAM, -1, team, chat_rand_range(900, 2400), line, now);
  plog("humanizer_chat trigger=event cat=%u flag=%c team=%u", (unsigned)cat, letter, (unsigned)team);
}

static void world_event(uint8_t cat, uint8_t team, unsigned cooldown_ms, ULONGLONG now) {
  if (now < chat_cat_cd_until[cat]) return;
  chat_cat_cd_until[cat] = now + (cooldown_ms * 100u) / chat_dir_freq_pct;
  chat_schedule_locked(cat, CHAT_CH_TEAM, -1, team, chat_rand_range(800, 2200), NULL, now);
  plog("humanizer_chat trigger=event cat=%u team=%u", (unsigned)cat, (unsigned)team);
}

static uint8_t world_vehicle_kind(const char *m) {
  if (chat_str_has_ci(m, "airship") || chat_str_has_ci(m, "zeppelin") || chat_str_has_ci(m, "armoredtrain") ||
      chat_str_has_ci(m, "dreadnought") || chat_str_has_ci(m, "char2c")) return 3;
  if (chat_model_is_tank(m)) return 1;
  if (chat_model_is_plane(m)) return 2;
  return 0;
}

/* Under chat_dir_lock, twice a second: who sits in what. A crewman who leaves a tank or a plane dead
   means it was destroyed. */
static void world_watch_vehicles(Addr local_player, unsigned local_team, unsigned owned, ULONGLONG now) {
  static ULONGLONG next_ms;
  static uint8_t kind_of[256], team_of[256];
  static unsigned round_generation;
  static bool behemoth_said;
  if (round_generation != chat_generation) {
    round_generation = chat_generation;
    behemoth_said = false;
    memset(kind_of, 0, sizeof(kind_of));
    memset(team_of, 0, sizeof(team_of));
  }
  if (now < next_ms || chat_gg_sent || !p1_mod || !playing_team(local_team)) return;
  next_ms = now + 500;
  if (owned > 254) owned = 254;
  for (unsigned idx = 0; idx <= owned; ++idx) {
    Addr p = (idx == owned) ? local_player : spot_ptr(p1_mod + 0xbb1c00 + 8u * idx);
    uint8_t kind = 0, team = 0;
    Addr body = p ? spot_ptr(p + 0x1d18) : 0;
    if (p) {
      team = (uint8_t)spot_int(p + 0x1c34);
      Addr veh = spot_ptr(p + 0x1d38);
      if (veh && veh != body && playing_team(team)) {
        Addr data = spot_ptr(veh + 0x30);
        char model[192] = {0};
        if (data && read_game_string(spot_ptr(data + 0x1d8), model, sizeof(model)) && model[0])
          kind = world_vehicle_kind(model);
      }
    }
    if ((kind_of[idx] == 1 || kind_of[idx] == 2) && !kind && p && (!body || !spot_soldier_alive(body)) &&
        now - chat_round_start_ms >= 30000u) {
      bool ours = team_of[idx] == local_team;
      uint8_t cat = kind_of[idx] == 1 ? (ours ? CHAT_CAT_TANK_LOST : CHAT_CAT_TANK_KILLED)
                                      : (ours ? CHAT_CAT_PLANE_LOST : CHAT_CAT_PLANE_DOWN);
      world_event(cat, (uint8_t)local_team, 25000u, now);
    }
    if (kind == 3 && !behemoth_said) {
      behemoth_said = true;
      world_event(team == local_team ? CHAT_CAT_BEHEMOTH_OURS : CHAT_CAT_BEHEMOTH_ENEMY,
                  (uint8_t)local_team, 60000u, now);
    }
    kind_of[idx] = kind;
    team_of[idx] = team;
  }
}

/* A conversation: in English most of the time, in Russian sometimes; its speakers match its language. */
static void world_meme(ULONGLONG now) {
  if (world_chain_count && chat_rand_u32() % 100u < 78u) {
    unsigned start = chat_rand_u32() % world_chain_count, pick = start;
    for (unsigned step = 0; step < world_chain_count; ++step) {
      unsigned i = (start + step) % world_chain_count;
      if (!world_chains[i].used) { pick = i; break; }
    }
    WorldChain *c = &world_chains[pick];
    if (c->used) for (unsigned i = 0; i < world_chain_count; ++i) world_chains[i].used = 0;
    c->used = 1;
    chat_cat_cd_until[CHAT_CAT_MEME_OPEN] = now + (95000u * 100u) / chat_dir_freq_pct;
    ULONGLONG t = chat_rand_range(700, 1800);
    chat_next_lock = 2;
    for (unsigned i = 0; i < c->count; ++i) {
      chat_schedule_locked(i ? CHAT_CAT_MEME_FOLLOW : CHAT_CAT_MEME_OPEN, CHAT_CH_ALL, -1, 0, t, c->line[i], now);
      t += chat_rand_range(2400, 4400);
    }
    chat_next_lock = 0;
    return;
  }
  chat_next_lock = world_row_count ? 1 : 0;
  chat_schedule_meme_chain_locked(now);
  chat_next_lock = 0;
}
