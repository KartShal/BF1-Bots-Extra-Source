/* Bot traits: an elite AntiTank bot (TankGewehr) lies down to shoot infantry, and hunts tanks.
   Included after llm_chat.inc. Config: [bots_extra] elite_at_prone (default 1), elite_at_vehicle_m (default 200). */

enum { TRAITS_LIE = 1, TRAITS_HOLD = 2, TRAITS_RISE = 4 };

/* phase: 0 stands, 1 goes prone, 2 lies */
typedef struct {
  Addr body;
  uint8_t phase;
  bool fired;
  ULONGLONG since, last_want, stand_until;
} TraitsProne;

/* Tank hunt of one elite bot. entity 0 = no target. */
typedef struct {
  Addr entity;
  SpotVec pos, vel;
  ULONGLONG pos_ms, seen_ms, ray_ms, search_ms, settle_ms, press_ms, next_shot_ms, empty_ms;
  bool prone_ok, pressed, acting;
  float err_yaw, err_pitch;
} TraitsHunt;

static bool traits_elite_prone = true;
static unsigned traits_vehicle_m = 200;
static TraitsProne traits_prone[256];
static TraitsHunt traits_hunt[256];
static unsigned traits_started, traits_lay, traits_failed, traits_asked;
static unsigned traits_vehicle_targets, traits_vehicle_shots, traits_vehicle_lost;
static unsigned traits_vehicle_logged[3];
static ULONGLONG traits_log_ms, traits_vehicle_log_ms;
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

/* Aim at the point, leading a moving target by its speed over the flight time. */
static void traits_hunt_angles(SpotVec eye, SpotVec at, SpotVec vel, float age_s, float *yaw, float *pitch) {
  float dx = at.x - eye.x, dy = at.y - eye.y, dz = at.z - eye.z;
  float d = sqrtf(dx * dx + dy * dy + dz * dz);
  float lead = age_s + d / 1000.0f;
  float px = at.x + vel.x * lead, py = at.y + vel.y * lead, pz = at.z + vel.z * lead;
  dx = px - eye.x;
  dy = py - eye.y;
  dz = pz - eye.z;
  *yaw = -atan2f(dx, dz);
  *pitch = atan2f(dy, fmaxf(hypotf(dx, dz), 1.0f));
}

/* Hold the trigger 120 ms, then pause. Returns true while the trigger is held. Pure, no game calls. */
static bool traits_hunt_trigger(TraitsHunt *h, bool can_fire, ULONGLONG now, unsigned pause_ms) {
  if (h->pressed) {
    if (now - h->press_ms >= 120 || !can_fire) {
      h->pressed = false;
      h->next_shot_ms = now + pause_ms;
      return false;
    }
    return true;
  }
  if (!can_fire || !h->settle_ms || now - h->settle_ms < 600 || now < h->next_shot_ms) return false;
  h->pressed = true;
  h->press_ms = now;
  return true;
}

/* 1 clear, 0 blocked, -1 unknown (no budget, or the game deferred the check). */
static int traits_ray(const SpotVec *a, const SpotVec *b, Addr from, Addr to) {
  if (!combat_raycast_ready || !p1_mod) return -1;
  int32_t budget = __atomic_load_n((int32_t *)(p1_mod + COMBAT_RAYCAST_BUDGET_RVA), __ATOMIC_RELAXED);
  if (budget <= 40) return -1;
  float fa[3] = {a->x, a->y, a->z}, fb[3] = {b->x, b->y, b->z};
  BYTE clear = ((CombatRaycastFn)(p1_mod + COMBAT_RAYCAST_RVA))(fa, fb, from, to, 0.25f);
  if (*(volatile BYTE *)(p1_mod + MOD_SIGHT_DEFERRED)) return -1;
  return clear ? 1 : 0;
}

/* Tank-like vehicle name, not an antitank gun or a train. */
static bool traits_vehicle_model(const char *m) {
  return chat_model_is_tank(m) && !chat_str_has_ci(m, "antitank") && !chat_str_has_ci(m, "train");
}

/* Magazine count of the elite rifle. -1 = not readable. */
static int traits_clip(Addr soldier) {
  Addr weapon = elite_live_weapon(soldier);
  Addr a = weapon ? spot_ptr(weapon + 0x288) : 0;
  Addr b = a ? spot_ptr(a + 0x2f0) : 0;
  int clip = -1;
  if (!b || spot_ptr(b) != spot_game + 0x2dfe890 || !spot_read(b + 0x220, &clip, sizeof clip)) return -1;
  return clip;
}

/* Live vehicle snapshot for the hunt. false = not a living tank of the other team with a driver. */
static bool traits_vehicle_read(Addr entity, unsigned team, CrewSnapshot *out) {
  if (!entity || !spot_game || !p1_mod || (team != 1 && team != 2)) return false;
  union { CrewSnapshot crew; BYTE native[0x160]; } live = {0};
  if (!((BYTE (*)(Addr, void *))(p1_mod + MOD_VEHICLE))(entity, &live)) return false;
  CrewSnapshot *v = &live.crew;
  v->model[sizeof v->model - 1] = 0;
  if (v->entity != entity || !v->seats || !v->count || v->count > 64 || v->team != 3 - team) return false;
  if (spot_ptr(entity) != spot_game + VEHICLE_VT) return false;
  Addr health = spot_ptr(entity + 0x210);
  Addr vt = spot_ptr(health);
  if (vt != spot_game + VEHICLE_HP_VT || spot_ptr(vt + 0xf0) != spot_game + VEHICLE_HP) return false;
  float hp = ((float (*)(Addr))(spot_game + VEHICLE_HP))(health);
  if (!(isfinite(hp) && hp > 0)) return false;
  Addr driver = seat_occupant(v, 0);
  if (!driver || driver == UINTPTR_MAX) return false;
  if (!isfinite(v->pos.x) || !isfinite(v->pos.y) || !isfinite(v->pos.z)) return false;
  *out = *v;
  return true;
}

/* Is there a tank to hunt this tick. Sets *foot to the bot's position. */
static bool traits_hunt_update(unsigned bot, unsigned team, Addr soldier, ULONGLONG now, SpotVec *foot) {
  TraitsHunt *h = &traits_hunt[bot];
  float bot_at[3];
  if (!traits_vehicle_m || !p1_mod || (team != 1 && team != 2) ||
      !((SightPosition)(p1_mod + 0xf3220))(soldier, bot_at) ||
      !isfinite(bot_at[0]) || !isfinite(bot_at[1]) || !isfinite(bot_at[2])) {
    h->entity = 0;
    return false;
  }
  *foot = (SpotVec){bot_at[0], bot_at[1], bot_at[2]};

  /* infantry close by comes first */
  CombatBotState *cb = &combat_bots[bot];
  if (cb->target_ms && now - cb->target_ms <= 1200u && cb->target_dist < 35.0f) {
    h->entity = 0;
    return false;
  }
  /* the elite rifle must be in hand */
  Addr weapon = elite_live_weapon(soldier);
  if (!weapon || ((Addr (*)(Addr))(p1_mod + 0xaabd0))(soldier) != weapon) {
    h->entity = 0;
    return false;
  }

  if (h->entity) {
    bool drop = false;
    if (now - h->pos_ms >= 100) {
      CrewSnapshot crew;
      if (!traits_vehicle_read(h->entity, team, &crew)) {
        drop = true;
      } else {
        float dt = (float)(now - h->pos_ms) / 1000.0f;
        SpotVec v = {(crew.pos.x - h->pos.x) / dt, (crew.pos.y - h->pos.y) / dt, (crew.pos.z - h->pos.z) / dt};
        if (sqrtf(v.x * v.x + v.y * v.y + v.z * v.z) > 30.0f) v = (SpotVec){0.0f, 0.0f, 0.0f};
        h->vel = (SpotVec){0.5f * h->vel.x + 0.5f * v.x, 0.5f * h->vel.y + 0.5f * v.y, 0.5f * h->vel.z + 0.5f * v.z};
        h->pos = crew.pos;
        h->pos_ms = now;
      }
    }
    if (!drop) {
      float dx = h->pos.x - foot->x, dy = h->pos.y - foot->y, dz = h->pos.z - foot->z;
      float dist = sqrtf(dx * dx + dy * dy + dz * dz);
      if (dist < 12.0f || dist > traits_vehicle_m + 15.0f) drop = true;
    }
    if (!drop && now - h->ray_ms >= 400) {
      float eye_y = traits_prone[bot].phase == 2 ? 0.4f : 1.5f;
      SpotVec eye = {foot->x, foot->y + eye_y, foot->z};
      SpotVec aim = {h->pos.x, h->pos.y + 1.3f, h->pos.z};
      h->ray_ms = now;
      if (traits_ray(&eye, &aim, soldier, h->entity) == 1) h->seen_ms = now;
    }
    if (!drop && now - h->seen_ms > 1800) drop = true;
    if (drop) {
      h->entity = 0;
      h->search_ms = now + 1000;
      traits_vehicle_lost++;
      return false;
    }
    return true;
  }

  if (now < h->search_ms) return false;
  h->search_ms = now + 500 + (bot % 7) * 30;
  unsigned count = spot_int(p1_mod + 0xb80498);
  if (count > 512) return false;

  /* three nearest tanks of the other team, in range, that are not fixed guns */
  Addr pick[3] = {0, 0, 0};
  float pick_d[3] = {0, 0, 0};
  unsigned picked = 0;
  for (unsigned i = 0; i < count; ++i) {
    const CrewSnapshot *row = (const CrewSnapshot *)(p1_mod + 0xb85060 + i * 0x140);
    if (row->team != 3 - team || !row->entity || !isfinite(row->pos.x) || !isfinite(row->pos.y) ||
        !isfinite(row->pos.z)) continue;
    float dx = row->pos.x - foot->x, dy = row->pos.y - foot->y, dz = row->pos.z - foot->z;
    float d = sqrtf(dx * dx + dy * dy + dz * dz);
    if (d < 12.0f || d > traits_vehicle_m) continue;
    char model[sizeof row->model];
    memcpy(model, row->model, sizeof model - 1);
    model[sizeof model - 1] = 0;
    if (!traits_vehicle_model(model)) continue;
    unsigned gun = ((unsigned (*)(const char *))(p1_mod + MOD_FIXED_KIND))(model);
    if (gun >= 1 && gun <= 3) continue;   /* fixed guns, the same kinds as in nearby_gun */
    if (picked == 3 && d >= pick_d[2]) continue;
    unsigned j = picked < 3 ? picked++ : 2;
    while (j > 0 && pick_d[j - 1] > d) {
      pick[j] = pick[j - 1];
      pick_d[j] = pick_d[j - 1];
      --j;
    }
    pick[j] = row->entity;
    pick_d[j] = d;
  }

  /* first visible one becomes the target: lying ray first, then standing */
  for (unsigned k = 0; k < picked; ++k) {
    CrewSnapshot crew;
    if (!traits_vehicle_read(pick[k], team, &crew)) continue;
    SpotVec aim = {crew.pos.x, crew.pos.y + 1.3f, crew.pos.z};
    SpotVec eye = {foot->x, foot->y + 0.4f, foot->z};
    bool prone_ok = true;
    if (traits_ray(&eye, &aim, soldier, pick[k]) != 1) {
      eye.y = foot->y + 1.5f;
      if (traits_ray(&eye, &aim, soldier, pick[k]) != 1) continue;
      prone_ok = false;
    }
    h->entity = pick[k];
    h->pos = crew.pos;
    h->vel = (SpotVec){0.0f, 0.0f, 0.0f};
    h->pos_ms = now;
    h->seen_ms = now;
    h->ray_ms = now;
    h->settle_ms = 0;
    h->press_ms = 0;
    h->next_shot_ms = 0;
    h->empty_ms = 0;
    h->pressed = false;
    h->prone_ok = prone_ok;
    traits_vehicle_targets++;
    const char *name = strrchr(crew.model, '/');
    plog("elite_at_vehicle bot=%u model=%s distance=%.0f prone=%u", bot, name ? name + 1 : crew.model, pick_d[k],
         prone_ok ? 1u : 0u);
    return true;
  }
  return false;
}

/* Aim at the tank and work the trigger. hold = keep the trigger up. */
static void traits_hunt_shoot(unsigned bot, Addr soldier, Addr entry_input, BYTE reloading, bool prone, bool hold,
                              SpotVec foot, ULONGLONG now) {
  TraitsHunt *h = &traits_hunt[bot];
  SpotVec eye = {foot.x, foot.y + (prone ? 0.4f : 1.5f), foot.z};
  SpotVec at = {h->pos.x, h->pos.y + 1.3f, h->pos.z};
  float yaw, pitch;
  traits_hunt_angles(eye, at, h->vel, (float)(now - h->pos_ms) / 1000.0f, &yaw, &pitch);
  human_set_aim(entry_input, yaw + h->err_yaw, pitch + h->err_pitch);
  human_set_action(bot, HUMAN_EIA_ZOOM, 1);
  if (hold) {
    human_set_action(bot, HUMAN_EIA_FIRE, 0);
    h->pressed = false;
    h->settle_ms = 0;
    return;
  }
  if (!h->settle_ms) h->settle_ms = now;
  int clip = traits_clip(soldier);
  if (clip == 0) {
    if (!h->empty_ms) h->empty_ms = now;
    if (now - h->empty_ms > 8000) {
      h->entity = 0;
      h->search_ms = now + 15000;
      human_set_action(bot, HUMAN_EIA_FIRE, 0);
      h->pressed = false;
      h->settle_ms = 0;
      return;
    }
  } else {
    h->empty_ms = 0;
  }
  bool can_fire = !reloading && clip != 0;
  bool was = h->pressed;
  bool fire = traits_hunt_trigger(h, can_fire, now, human_rand_range(1600, 2600));
  if (fire && !was) traits_vehicle_shots++;
  if (was && !fire) {
    /* new aim error after each release: up to 0.006 rad either way */
    h->err_yaw = ((float)human_rand_range(0, 1200) / 1200.0f * 2.0f - 1.0f) * 0.006f;
    h->err_pitch = ((float)human_rand_range(0, 1200) / 1200.0f * 2.0f - 1.0f) * 0.006f;
  }
  human_set_action(bot, HUMAN_EIA_FIRE, fire ? 1 : 0);
}

/* Called from humanizer_infantry_tick_body before the Nemesis hook. true = the tick is handled. */
static bool traits_infantry_tick(unsigned bot, Addr soldier, Addr entry_input, BYTE firing, BYTE reloading,
                                 ULONGLONG now) {
  if (!traits_elite_prone || bot >= 254) return false;
  TraitsProne *s = &traits_prone[bot];
  TraitsHunt *h = &traits_hunt[bot];
  const EliteAttempt *a = elite_pending + bot;
  bool elite = a->verified && !a->expired && a->kind == 2 && a->body == soldier;
  if (!elite) {
    memset(s, 0, sizeof *s);
    memset(h, 0, sizeof *h);
    return false;
  }
  if (s->body != soldier) {
    memset(s, 0, sizeof *s);
    memset(h, 0, sizeof *h);
    s->body = soldier;
  }

  SpotVec foot = {0.0f, 0.0f, 0.0f};
  bool hunting = traits_hunt_update(bot, a->team, soldier, now, &foot);

  CombatBotState *cb = &combat_bots[bot];
  bool close = cb->target_ms && now - cb->target_ms <= 2200u && cb->target_dist < 12.0f;
  int pose = s->phase != 0 ? human_read_soldier_pose(soldier) : -1;
  uint8_t prev_phase = s->phase;
  bool prev_fired = s->fired;   /* stays true after standing up, until the next lie */

  unsigned r = traits_prone_step(s, firing != 0 || hunting, hunting ? h->prone_ok : !close, reloading != 0, pose,
                                 now);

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
  if (now - traits_vehicle_log_ms >= 60000u &&
      (traits_vehicle_targets != traits_vehicle_logged[0] || traits_vehicle_shots != traits_vehicle_logged[1] ||
       traits_vehicle_lost != traits_vehicle_logged[2])) {
    plog("elite_at_vehicle targets=%u shots=%u lost=%u", traits_vehicle_targets, traits_vehicle_shots,
         traits_vehicle_lost);
    traits_vehicle_log_ms = now;
    traits_vehicle_logged[0] = traits_vehicle_targets;
    traits_vehicle_logged[1] = traits_vehicle_shots;
    traits_vehicle_logged[2] = traits_vehicle_lost;
  }

  /* no prone for this tank: stand, stop moving, shoot from the feet */
  if (hunting && !h->prone_ok && s->phase == 0) {
    human_set_analog(entry_input, HUMAN_EIA_THROTTLE, 0.0f);
    human_set_analog(entry_input, HUMAN_EIA_STRAFE, 0.0f);
    human_set_action(bot, HUMAN_EIA_SPRINT, 0);
    human_set_action(bot, HUMAN_EIA_JUMP, 0);
    human_jump_release_pending[bot] = false;
    human_set_pose(soldier, bot, 0);
    cb->want_pose = 0;
    cb->pose_owned = false;
    traits_hunt_shoot(bot, soldier, entry_input, reloading, false, false, foot, now);
    h->acting = true;
    return true;
  }
  /* any other tick ends the hunt's firing */
  if (h->acting && !(hunting && (r & TRAITS_LIE))) {
    human_set_action(bot, HUMAN_EIA_FIRE, 0);
    human_set_action(bot, HUMAN_EIA_ZOOM, 0);
    h->pressed = false;
    h->settle_ms = 0;
    h->acting = false;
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
  if (hunting) {
    traits_hunt_shoot(bot, soldier, entry_input, reloading, true, (r & TRAITS_HOLD) != 0, foot, now);
    h->acting = true;
  }
  return true;
}

/* Reads [bots_extra] elite_at_prone and elite_at_vehicle_m once at start. */
static void configure_bot_traits(const WCHAR *ini) {
  traits_elite_prone = GetPrivateProfileIntW(L"bots_extra", L"elite_at_prone", 1, ini) == 1;
  int m = (int)GetPrivateProfileIntW(L"bots_extra", L"elite_at_vehicle_m", 200, ini);
  traits_vehicle_m = m == 0 ? 0u : (m >= 50 && m <= 300) ? (unsigned)m : 200u;
  memset(traits_prone, 0, sizeof traits_prone);
  memset(traits_hunt, 0, sizeof traits_hunt);
  plog("bots_extra elite_at_prone=%u elite_at_vehicle_m=%u", traits_elite_prone ? 1u : 0u, traits_vehicle_m);
}
