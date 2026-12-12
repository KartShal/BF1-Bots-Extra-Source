/* Bot traits: an elite AntiTank bot (TankGewehr) lies down to shoot infantry.
   Included after llm_chat.inc. Config: [bots_extra] elite_at_prone (default 1). */

enum { TRAITS_LIE = 1, TRAITS_HOLD = 2, TRAITS_RISE = 4 };

/* phase: 0 stands, 1 goes prone, 2 lies */
typedef struct {
  Addr body;
  uint8_t phase;
  bool fired;
  ULONGLONG since, last_want, stand_until;
} TraitsProne;

static bool traits_elite_prone = true;
static TraitsProne traits_prone[256];
static unsigned traits_started, traits_lay, traits_failed, traits_asked;
static ULONGLONG traits_log_ms;
static unsigned traits_log_started;

/* Pure state machine, no game calls. Returns a mask of TRAITS_* actions. */
static unsigned traits_prone_step(TraitsProne *s, bool want_fire, bool can_prone, bool reloading, int pose,
                                  ULONGLONG now) {
  if (s->phase == 0) {
    if (!want_fire || !can_prone || now < s->stand_until) return 0;
    s->phase = 1;
    s->since = now;
    s->last_want = now;
    s->fired = false;
    return TRAITS_LIE | TRAITS_HOLD;
  }
  if (want_fire || (s->phase == 2 && reloading)) s->last_want = now;
  if (!can_prone) {
    s->phase = 0;
    s->stand_until = now + 2000;
    return TRAITS_RISE;
  }
  if (s->phase == 1) {
    if (pose == 2) {
      s->phase = 2;
      s->since = now;
      return TRAITS_LIE | TRAITS_HOLD;
    }
    if (now - s->since >= 1500) {
      s->phase = 0;
      s->stand_until = now + 6000;
      return TRAITS_RISE;
    }
    return TRAITS_LIE | TRAITS_HOLD;
  }
  /* phase 2: lying, fire is held for the first 350 ms */
  if (now - s->since < 350) return TRAITS_LIE | TRAITS_HOLD;
  if (want_fire) s->fired = true;
  if (now - s->last_want >= 3500 || now - s->since >= 12000) {
    s->phase = 0;
    s->stand_until = now + (s->fired ? 1500 : 8000);
    return TRAITS_RISE;
  }
  return TRAITS_LIE;
}

/* Called from humanizer_infantry_tick_body before the Nemesis hook. true = the tick is handled. */
static bool traits_infantry_tick(unsigned bot, Addr soldier, Addr entry_input, BYTE firing, BYTE reloading,
                                 ULONGLONG now) {
  if (!traits_elite_prone || bot >= 254) return false;
  TraitsProne *s = &traits_prone[bot];
  const EliteAttempt *a = elite_pending + bot;
  bool elite = a->verified && !a->expired && a->kind == 2 && a->body == soldier;
  if (!elite) {
    memset(s, 0, sizeof *s);
    return false;
  }
  if (s->body != soldier) {
    memset(s, 0, sizeof *s);
    s->body = soldier;
  }

  CombatBotState *cb = &combat_bots[bot];
  bool close = cb->target_ms && now - cb->target_ms <= 2200u && cb->target_dist < 12.0f;
  int pose = s->phase != 0 ? human_read_soldier_pose(soldier) : -1;
  uint8_t prev_phase = s->phase;
  bool prev_fired = s->fired;   /* stays true after standing up, until the next lie */

  unsigned r = traits_prone_step(s, firing != 0, !close, reloading != 0, pose, now);

  if (prev_phase == 0 && s->phase == 1) traits_started++;
  if (prev_phase == 1 && s->phase == 2) traits_lay++;
  if (prev_phase == 1 && s->phase == 0) traits_failed++;
  if (!prev_fired && s->fired) traits_asked++;   /* the bot asked to fire; not proof of a real shot */
  if (now - traits_log_ms >= 60000u && traits_started != traits_log_started) {
    plog("elite_at_prone started=%u lay=%u failed=%u fire_asked=%u", traits_started, traits_lay, traits_failed,
         traits_asked);
    traits_log_ms = now;
    traits_log_started = traits_started;
  }

  if (r == 0) return false;
  if (r & TRAITS_RISE) {
    human_set_pose(soldier, bot, 0);
    cb->want_pose = 0;
    cb->pose_owned = false;
    return false;
  }
  /* TRAITS_LIE */
  human_set_pose(soldier, bot, 2);
  cb->want_pose = 2;
  cb->pose_owned = false;
  cb->cover_mode = COVER_NONE;
  human_set_analog(entry_input, HUMAN_EIA_THROTTLE, 0.0f);
  human_set_analog(entry_input, HUMAN_EIA_STRAFE, 0.0f);
  human_set_action(bot, HUMAN_EIA_SPRINT, 0);
  human_set_action(bot, HUMAN_EIA_JUMP, 0);
  human_jump_release_pending[bot] = false;
  if (r & TRAITS_HOLD) human_set_action(bot, HUMAN_EIA_FIRE, 0);
  return true;
}

/* Reads [bots_extra] elite_at_prone once at start. */
static void configure_bot_traits(const WCHAR *ini) {
  traits_elite_prone = GetPrivateProfileIntW(L"bots_extra", L"elite_at_prone", 1, ini) == 1;
  memset(traits_prone, 0, sizeof traits_prone);
  plog("bots_extra elite_at_prone=%u", traits_elite_prone ? 1u : 0u);
}
