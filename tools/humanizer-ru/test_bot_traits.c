/* Standalone test for the bot traits state machine (traits_prone_step only, no game calls). */
#include "../proxy.c"
#include <assert.h>
#include <stdio.h>
#include <string.h>

static void reset(TraitsProne *s) { memset(s, 0, sizeof *s); }

/* 1) not wanting to fire -> stays standing. */
static void case_idle(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, false, true, false, -1, 1000) == 0);
  assert(s.phase == 0);
}

/* 2) normal path 0 -> 1 -> 2; fire held for the first 350 ms of lying, allowed after. */
static void case_normal(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 1000) == (TRAITS_LIE | TRAITS_HOLD));
  assert(s.phase == 1);
  assert(traits_prone_step(&s, true, true, false, 2, 1100) == (TRAITS_LIE | TRAITS_HOLD));
  assert(s.phase == 2);
  assert(traits_prone_step(&s, true, true, false, 2, 1200) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 2, 1449) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 2, 1450) == TRAITS_LIE);
  assert(s.fired);
  printf("PASS normal 0->1->2, fire after 350 ms\n");
}

/* 3) does not lie down in 1500 ms -> stands and does not try for 6 s. */
static void case_no_lie(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 0) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 0, 500) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 0, 1500) == TRAITS_RISE);
  assert(s.phase == 0 && s.stand_until == 7500);
  assert(traits_prone_step(&s, true, true, false, 0, 1600) == 0);
  assert(traits_prone_step(&s, true, true, false, 0, 7499) == 0);
  assert(traits_prone_step(&s, true, true, false, 0, 7500) == (TRAITS_LIE | TRAITS_HOLD));
  printf("PASS no lie in 1500 ms -> stand 6 s\n");
}

/* 4) enemy close -> stands up, no retry for 2 s. */
static void case_close_enemy(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 0) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, false, false, 1, 100) == TRAITS_RISE);
  assert(s.stand_until == 2100);
  assert(traits_prone_step(&s, true, true, false, -1, 2099) == 0);
  assert(traits_prone_step(&s, true, true, false, -1, 2100) == (TRAITS_LIE | TRAITS_HOLD));
  printf("PASS close enemy -> stand 2 s\n");
}

/* 5) lies and does not shoot -> 3.5 s without fire -> stands, pause 8 s. */
static void case_lay_no_shot(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 0) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, false, true, false, 2, 100) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, false, true, false, 2, 3499) == TRAITS_LIE);
  assert(traits_prone_step(&s, false, true, false, 2, 3500) == TRAITS_RISE);
  assert(!s.fired && s.stand_until == 11500);
  printf("PASS lay without shots -> pause 8 s\n");
}

/* 6) lies and shoots -> stands, pause 1.5 s. */
static void case_lay_shot(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 0) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 2, 100) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 2, 450) == TRAITS_LIE);
  assert(s.fired);
  assert(traits_prone_step(&s, false, true, false, 2, 3949) == TRAITS_LIE);
  assert(traits_prone_step(&s, false, true, false, 2, 3950) == TRAITS_RISE);
  assert(s.stand_until == 5450);
  printf("PASS lay with shot -> pause 1.5 s\n");
}

/* 7) reloading keeps it prone (no stand-up on reload); 12 s limit still applies. */
static void case_reload(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 0) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, false, true, false, 2, 100) == (TRAITS_LIE | TRAITS_HOLD));
  for (ULONGLONG t = 600; t <= 11600; t += 500)
    assert(traits_prone_step(&s, false, true, true, 2, t) == TRAITS_LIE);
  assert(traits_prone_step(&s, false, true, true, 2, 12100) == TRAITS_RISE);
  assert(s.stand_until == 20100);
  printf("PASS reload does not stand, 12 s limit\n");
}

/* 8) continuous fire -> 12 s limit ends the lie, pause 1.5 s. */
static void case_limit(void) {
  TraitsProne s; reset(&s);
  assert(traits_prone_step(&s, true, true, false, -1, 0) == (TRAITS_LIE | TRAITS_HOLD));
  assert(traits_prone_step(&s, true, true, false, 2, 100) == (TRAITS_LIE | TRAITS_HOLD));
  for (ULONGLONG t = 500; t <= 11500; t += 500)
    assert(traits_prone_step(&s, true, true, false, 2, t) == TRAITS_LIE);
  assert(traits_prone_step(&s, true, true, false, 2, 12100) == TRAITS_RISE);
  assert(s.stand_until == 13600);
  printf("PASS 12 s limit with fire -> pause 1.5 s\n");
}

/* 9) elite AntiTank rifle (kind 2) is a sniper class only while the attempt is verified and alive. */
static void case_rifle_class(void) {
  unsigned char *mod = calloc(1, 0xeb5540 + 0x80 * 256 + 0x100);
  assert(mod);
  p1_mod = (Addr)mod;
  EliteAttempt *a = elite_pending + 5;
  memset(a, 0, sizeof *a);
  assert(combat_get_bot_wclass(5) != WCLASS_SCOUT_SNIPER);
  a->verified = true;
  a->kind = 2;
  assert(combat_get_bot_wclass(5) == WCLASS_SCOUT_SNIPER);
  assert(combat_max_range_for_class(combat_get_bot_wclass(5)) == 180.0f);
  a->expired = true;
  assert(combat_get_bot_wclass(5) != WCLASS_SCOUT_SNIPER);
  a->expired = false;
  a->kind = 0;
  assert(combat_get_bot_wclass(5) != WCLASS_SCOUT_SNIPER);
  memset(a, 0, sizeof *a);
  assert(combat_get_bot_wclass(5) != WCLASS_SCOUT_SNIPER);
  p1_mod = 0;
  free(mod);
  printf("PASS elite rifle is a sniper class\n");
}

/* 10) hunt aim: straight ahead is 0; a target to the side is -pi/2; up 10 m at 100 m; lead 2 m at 200 m. */
static void case_hunt_angles(void) {
  SpotVec eye = {0, 0, 0}, still = {0, 0, 0};
  float yaw, pitch;
  traits_hunt_angles(eye, (SpotVec){0, 0, 100}, still, 0, &yaw, &pitch);
  assert(fabsf(yaw) < 1e-6f && fabsf(pitch) < 1e-6f);
  traits_hunt_angles(eye, (SpotVec){100, 0, 0}, still, 0, &yaw, &pitch);
  assert(fabsf(yaw + 1.5707963f) < 1e-5f && fabsf(pitch) < 1e-6f);
  traits_hunt_angles(eye, (SpotVec){0, 10, 100}, still, 0, &yaw, &pitch);
  assert(fabsf(pitch - 0.0997f) < 1e-3f);
  traits_hunt_angles(eye, (SpotVec){0, 0, 200}, (SpotVec){10, 0, 0}, 0, &yaw, &pitch);
  assert(fabsf(yaw + atan2f(2.0f, 200.0f)) < 1e-5f);
  printf("PASS hunt angles\n");
}

/* 11) hunt trigger: nothing before 600 ms after settle; hold 120 ms; pause; no fire without ammo. */
static void case_hunt_trigger(void) {
  TraitsHunt h; memset(&h, 0, sizeof h);
  h.settle_ms = 1000;
  assert(!traits_hunt_trigger(&h, true, 1599, 500));
  assert(traits_hunt_trigger(&h, true, 1600, 500) && h.pressed);
  assert(traits_hunt_trigger(&h, true, 1719, 500) && h.pressed);
  assert(!traits_hunt_trigger(&h, true, 1720, 500) && !h.pressed);
  assert(!traits_hunt_trigger(&h, true, 2219, 500));
  assert(traits_hunt_trigger(&h, true, 2220, 500) && h.pressed);
  assert(!traits_hunt_trigger(&h, false, 2300, 500) && !h.pressed);
  printf("PASS hunt trigger\n");
}

/* 12) which vehicle models are hunted. */
static void case_vehicle_model(void) {
  assert(traits_vehicle_model("Gameplay/Vehicles/GBR_MarkV/GBR_MarkV"));
  assert(traits_vehicle_model("GER_A7V"));
  assert(traits_vehicle_model("GBR_RollsRoyce_ArmoredCar"));
  assert(traits_vehicle_model("GER_Romfell"));
  assert(!traits_vehicle_model("Horse"));
  assert(!traits_vehicle_model("GBR_Bristol_F2B"));
  assert(!traits_vehicle_model("GER_NSU_1914"));
  assert(!traits_vehicle_model("GER_FK_96"));
  assert(!traits_vehicle_model("GBR_VickersHMG_Trench"));
  printf("PASS vehicle model\n");
}

int main(void) {
  setvbuf(stdout, NULL, _IONBF, 0);
  case_idle();
  case_normal();
  case_no_lie();
  case_close_enemy();
  case_lay_no_shot();
  case_lay_shot();
  case_reload();
  case_limit();
  case_rifle_class();
  case_hunt_angles();
  case_hunt_trigger();
  case_vehicle_model();
  puts("bot traits test ok");
  return 0;
}
