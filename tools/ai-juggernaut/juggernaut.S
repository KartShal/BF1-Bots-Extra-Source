/* Added to dinput8.dll of the AI patch 0.8.1 (MIT, moom1zzziii-glitch/bf1_bot-Optimize) by patch.py.
   The patch chooses an elite kit for a bot in a loop over the team's kits. Its type 5 ("SentrySMG") exists on no map,
   so patch.py renames it "Juggerbot", and this code decides whether the team may have one more of them now.
   Settings, section [OfflineAI] of the game's settings file: JuggernautPerTeam (1; 0 is off), JuggernautEnemyOnly (1).
   All addresses are RVAs of that one file; patch.py checks its SHA-256 first. */
.intel_syntax noprefix
.text
.set BASE,        0x226000  /* a new section after the last one of the file */
.set ACCEPT,      0x117bb   /* the loop goes on with this kit */
.set REJECT,      0x11720   /* the loop takes the next kit */
.set SPOT_INT,    0xc930    /* int read(address), -1 if it cannot be read */
.set GET_INT,     0x2165e8  /* import: GetPrivateProfileIntW */
.set SECTION,     0x4c9ec   /* L"OfflineAI" */
.set FILE_NAME,   0x8e7e0   /* the settings file */
.set IS_SERVER,   0x9e839
.set HUMAN,       0x89a50   /* the player of this PC */
.set GUEST_TEAMS, 0x8995c   /* dedicated server: a bit per team that has people */
.set SEATS,       0x8e440   /* [2][8] of 56 bytes: player 0, kit 8, kind 36 */
.set KIND,        5
.set OWNED,       0xdb40    /* int number of the bot that owns this player, -1 if none */
.set SPOT_PTR,    0xda70    /* pointer read(address), 0 if it cannot be read */
.set SET_ROLE,    0x89bd0   /* the game's function: player, kit. It only swaps player+0x11a8 and the two use counts. */
.set CHANGED,     0xe70e10-0xcf8490 /* from it to the game's function: player+0x1cb0, bits of the fields to send to the players */
.set LOG,         0x5990    /* writes a line: format, up to 3 values */
.set KEPT_ON,     0x28128   /* the count of elite bots that are out */
.set NOT_OUT,     0x280e5
.set RELEASED,    0x5f11
.set NOT_SPAWNED, 0x5f40
.set SPAWNED,     0x28e04
.set LOG_SPAWNED, 0x4f5d0

start:
/* In place of "bt edi, eax; jae REJECT". eax: type, edi: enabled types, r14d: side 0/1,
   [rsp+0x48]: the kit (r9), [rsp+0x50]: the bot's own seat. edi is reloaded on every turn of the loop. */
    bt   edi, eax
    jae  1f
    cmp  eax, KIND
    jne  2f
    mov  edi, eax
    mov  ecx, r14d
    mov  rdx, [rsp+0x50]
    call allowed
    test eax, eax
    mov  eax, edi
    mov  r9, [rsp+0x48]
    jne  2f
1:  jmp  start+(REJECT-BASE)
2:  jmp  start+(ACCEPT-BASE)

/* ecx: side, rdx: own seat. eax: 1 if one more Juggernaut may join this side. */
allowed:
    push rbx
    push rsi
    push rdi
    push r12
    sub  rsp, 0x28
    mov  esi, ecx
    mov  r12, rdx
    lea  rdx, [rip+enemy_only]
    call setting
    test eax, eax
    je   count
    cmp  byte ptr [rip+start+(IS_SERVER-BASE)], 0
    jne  server
    mov  rcx, [rip+start+(HUMAN-BASE)]
    test rcx, rcx
    je   no
    add  rcx, 0x1c34
    call start+(SPOT_INT-BASE)
    dec  eax
    cmp  eax, esi
    je   no
    jmp  count
server:
    lea  ecx, [rsi+1]
    mov  eax, [rip+start+(GUEST_TEAMS-BASE)]
    bt   eax, ecx
    jb   no
count:
    lea  rdx, [rip+per_team]
    call setting
    mov  ebx, eax
    imul eax, esi, 8*56
    lea  rdi, [rip+start+(SEATS-BASE)]
    add  rdi, rax
    mov  ecx, 8
3:  cmp  rdi, r12
    je   4f
    cmp  qword ptr [rdi], 0
    je   4f
    cmp  qword ptr [rdi+8], 0
    je   4f
    cmp  dword ptr [rdi+36], KIND
    jne  4f
    dec  ebx
4:  add  rdi, 56
    dec  ecx
    jne  3b
    xor  eax, eax
    test ebx, ebx
    setg al
    jmp  out
no: xor  eax, eax
out:
    add  rsp, 0x28
    pop  r12
    pop  rdi
    pop  rsi
    pop  rbx
    ret

/* rdx: name. eax: its number, 1 if it is not set. */
setting:
    sub  rsp, 0x28
    lea  rcx, [rip+start+(SECTION-BASE)]
    mov  r8d, 1
    lea  r9, [rip+start+(FILE_NAME-BASE)]
    call qword ptr [rip+start+(GET_INT-BASE)]
    add  rsp, 0x28
    ret

/* The class of a bot. The patch gives an elite bot its ordinary role back before it comes out, so the game shows the mark
   of an ordinary class and pays the points for one. Now the bot has the role of its elite kit from here, when it is out,
   until the seat is released. The ordinary role is kept in seat+40: that time is read only until the bot is out.
   In place of "mov byte ptr [rbx+49], 1; lea rcx, LOG_SPAWNED". rbx: the seat. */
.globl spawned
spawned:
    mov  byte ptr [rbx+49], 1
    call role
    mov  [rbx+40], rax
    test rax, rax
    je   5f
    mov  rdx, [rbx+8]
    call set_role
5:  mov  rax, [rsp+0x118]
    mov  edx, [rbx+36]
    lea  rcx, [rip+start+(LOG_SPAWNED-BASE)]
    jmp  start+(SPAWNED-BASE)

/* Every look at the seat of a bot, a few times a second. If something gave the living bot an ordinary role again, it gets
   the elite one back, and the log says so (3 times for a seat; seat+50 counts, these bytes are not used and are cleared with it).
   In place of "cmp byte ptr [rbx+49], 0; jne KEPT_ON". rbx: the seat; r11 is needed if the bot is not out yet. */
.globl looked
looked:
    cmp  byte ptr [rbx+49], 0
    je   start+(NOT_OUT-BASE)
    cmp  qword ptr [rbx+40], 0
    je   7f
    call role
    test rax, rax
    je   7f
    cmp  rax, [rbx+8]
    je   7f
    lea  rcx, [rax+0x58]        /* the category: 0 is an ordinary class. Another elite kit was picked up by the bot itself. */
    call start+(SPOT_INT-BASE)
    test eax, eax
    jne  7f
    mov  rcx, [rbx+24]          /* the soldier; a dead one keeps the role that the game or the bot mod gave the player */
    add  rcx, 0x210
    call start+(SPOT_PTR-BASE)
    lea  rcx, [rax+0x20]        /* health, a float: as a number it is above 0 exactly when the health is */
    call start+(SPOT_INT-BASE)
    test eax, eax
    jle  7f
    mov  rdx, [rbx+8]
    call set_role
    cmp  byte ptr [rbx+50], 3
    jae  7f
    inc  byte ptr [rbx+50]
    lea  rcx, [rip+lost]
    mov  edx, [rbx+32]
    call start+(LOG-BASE)
7:  jmp  start+(KEPT_ON-BASE)

/* In place of "cmp byte ptr [rbx+49], 0; je NOT_SPAWNED" in the release of a seat. rbx: the seat. */
.globl released
released:
    cmp  byte ptr [rbx+49], 0
    je   start+(NOT_SPAWNED-BASE)
    mov  rcx, [rbx]
    call start+(OWNED-BASE)
    cmp  eax, [rbx+32]
    jne  6f
    call role
    xor  r8d, r8d
    cmp  rax, [rbx+8]
    sete r8b
    mov  edx, [rbx+32]
    movzx r9d, byte ptr [rbx+50]
    lea  rcx, [rip+ended]
    call start+(LOG-BASE)
    call role
    cmp  rax, [rbx+8]
    jne  6f
    mov  rdx, [rbx+40]
    test rdx, rdx
    je   6f
    call set_role
6:  jmp  start+(RELEASED-BASE)

role:
    mov  rcx, [rbx]
    add  rcx, 0x11a8
    jmp  start+(SPOT_PTR-BASE)

/* rdx: the kit. Then the player's class is marked as changed, as the game does after each such call: without the mark
   the players are not told, and the death screen keeps the ordinary class. Called with rsp on a multiple of 16. */
set_role:
    sub  rsp, 0x28
    mov  rcx, [rbx]
    call qword ptr [rip+start+(SET_ROLE-BASE)]
    mov  rcx, [rbx]
    add  rcx, 0x1cb0
    mov  edx, 0x80
    mov  rax, [rip+start+(SET_ROLE-BASE)]
    add  rax, CHANGED
    call rax
    add  rsp, 0x28
    ret

lost:       .asciz "test5 elite bot=%u stage=class_lost"
ended:      .asciz "test5 elite bot=%u class_at_end=%u lost=%u"
.balign 2
enemy_only: .string16 "JuggernautEnemyOnly"
per_team:   .string16 "JuggernautPerTeam"
