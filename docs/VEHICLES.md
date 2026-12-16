# Параметры техники

Разбор файлов игры (Steam 27067632) 16 декабря 2026, только чтение. Значения — как в игре без модов. **Ни одна правка отсюда ещё не собиралась в мод и в игре не проверялась**; смысл полей выведен из их имён и значений.

## Где что лежит

| Что хочется менять | Файл | Поле | Правка действует на |
|---|---|---|---|
| ХП корпуса | чертёж машины (`Gameplay/Vehicles/<машина>/<машина>`) | `VehicleEntityData`: `Front/Rear/Left/RightHealthZone.MaxHealth`, все четыре одинаковые, урон общий (`HealthZonesShareDamage`) | одну модель |
| Прочность гусениц, двигателя, узлов | чертёж машины | `AngleDamageEntityData.MaxHealth` (у Mark V: 100 и 300) | одну модель, по узлам |
| Броня в целом | чертёж машины | `VehicleEntityData.ArmorMultiplier` (везде 1) | одну модель |
| Урон по углу попадания, рикошеты | чертёж + `Gameplay/Vehicles/common/angleDamage/*` | `DamageModifierCurve*`, `MaxHitAngleForGlancingHit` 20, `MinHitAngleForCriticalHit` 75 | кривые общие |
| Порог «выведена из строя» | чертёж машины | `DisabledDamageThreshold`, `ClearDisabledDamageThreshold` | одну модель |
| Самовосстановление | чертёж машины | `RegenerationRate`, `RegenerationDelay`, `DecayRate` | одну модель |
| Скорость починки | чертёж машины | `RepairRateModifier` (1) | одну модель |
| Урон от воды, от переворота, от удара | чертёж машины | `WaterDamage`, `UpsideDownDamage`, `VelocityDamageThreshold` / `VelocityDamageMagnifier` | одну модель |
| Темп стрельбы | файл оружия (`Gameplay/Vehicles/common/WeaponData/...`) | `RateOfFire` | всех, у кого этот файл |
| Магазин | файл оружия | `MagazineCapacity` (-1 = бесконечный) | всех, у кого этот файл |
| Перезарядка | файл оружия | `ReloadTime`, `ReloadType` (магазин или по одному); ещё `WeaponComponentData.ReloadTimeMultiplier` в чертеже машины | файл: всех с ним; множитель: одну модель |
| Перегрев | файл оружия | `OverHeat`: `HeatPerBullet`, `HeatDropPerSecond`, `OverHeatPenaltyTime`, `OverHeatThreshold`; ещё `OverheatDropPerSecondMultiplier` в чертеже | файл: всех с ним; множитель: одну модель |
| Урон оружия | файл снаряда; множители в чертеже | `WeaponComponentData.DamageMultiplier`, `ExplosionDamageMultiplier` | множители: одну модель |
| Скорость снаряда | файл оружия | `InitialSpeed` | всех с ним |
| Перк «быстрая зарядка» | `.../Unlocks/U_*_Equipment_SpeedLoad` | `ReloadFactor` (у Mark V 0,85) | одну модель |
| Кулдаун способности | `Gameplay/Vehicles/common/EquipmentData/Vehicle_Equipment_*` | `ReloadTime`; зарядов — `MagazineCapacity` | всю технику с этой способностью |
| Мощность наземной машины | чертёж машины | `CombustionEngineConfigData`: `EnginePowerMultiplier`, `TorqueCurvePoints`, `RpmMax` | одну модель |
| Максималка / разгон | чертёж машины | `GearboxConfigData`: `ForwardGearRatios`, `ForwardGearSpeeds`, `GearChangeTime`; `VehicleConfigData.BodyMass` | одну модель |
| Задний ход | чертёж машины | `MaxReverseSpeed`, `ReverseGearRatios` | одну модель |
| Тяга самолёта, корабля, дирижабля | чертёж машины | `JetEngineConfigData.ForceMagnitudeMultiplier` (у L30 ещё `PropellerEngineConfigData`) | одну модель |
| Форсаж самолёта | чертёж + способность `SpeedBoost` | `JetEngineConfigData.Boost`: `ForwardStrength` 1,75, `DissipationTime` 5, `RecoveryTime` 1 | одну модель |
| Поворот наземной машины | чертёж машины | `VehicleConfigData.Input.YawInertia*`; кривая `WheelConfig*.SteeringSensitivity` (скорость → чувствительность); у гусеничных `TrackedSteeringConfig.YawAsThrottleScale`, `TrackedTurnSpeedLimit` | одну модель |
| Подвеска, сцепление | чертёж машины | `WheelConfigData` / `WheelConfigTrackedData`: `Spring.*`, поля трения | одну модель |
| Маневренность самолёта | файлы крыльев, три набора: `Scout_*`, `2Seater_*`, `Bomber_*` (у Муромца ещё `HeavyBomber_*`) | `WingPhysicsData`: `Lift`, `FlapLift`, `FlapTurnSpeed`, `Drag`, `FlapDrag` | **весь класс сразу** (все истребители, все штурмовики или все бомбардировщики) |
| Скорость поворота башни | чертёж машины | `AimingAngularSpeedConstraints.YawSpeed` / `PitchSpeed` (200 у Mark V, Путилова, крепостных башен, береговой пушки, Astra-Torres; у остальных такого поля нет) | одну модель |
| Скорость наводки в прицеле | `Gameplay/Weapons/Common/AimingControllers/Vehicle/Aim_Default_*` | `ZoomLevelData.LookSpeedMultiplier` | всех с этим файлом |
| Углы наводки орудия | чертёж машины | `AimingConstraints`: `MinYaw`, `MaxYaw`, `MinPitch`, `MaxPitch` | одно место в одной модели |
| Время появления заново | мод не нужен | аргумент запуска `Server.VehicleRespawnTimeScale` (в меню уже есть) | всю технику |

## Что не найдено или не ясно

- Скорость лошади: в чертеже нет ни двигателя, ни передач. Вероятно, задана анимацией, а анимации Frosty не правит.
- Скорость бронепоезда: в чертеже нет двигателя и передач; искать, видимо, в файлах карт (путь поезда). Не искали.
- Скорость в км/ч: в файлах её нет, она получается из физики. Менять можно, но итог подбирается пробами в игре.
- Поле аварийного ремонта `EmergencyRepairHealth` (30, у самолётов 185): сколько ХП ремонт возвращает на самом деле, по файлам не проверено.
- У четырёх броневиков (Rolls-Royce, Romfell, Ehrhardt, F.T.) записано `RegenerationRate` 104 и `DecayRate` 8, у остальных нули. Как это работает в игре, не разобрано.
- ХП лошади записано дважды: 500 в `VehicleEntityData` и 600 в `HorseHealthComponentData`. Какое главное, не проверено.

## Как менять

Всё из таблицы это обычные числа в EBX: подходит та же схема, что у модов оружия (замена байт на месте, см. `NOTES.md`, «Как делать моды данных»). Первую пробу стоит сделать на одной машине и одном числе, например ХП Mark V, и только потом собирать остальное.

## Здоровье

| Техника | ХП | Ниже этого «выведена из строя» | Поле аварийного ремонта |
|---|---:|---:|---:|
| **Танки** | | | |
| Mark V | 1000 | 150 | 30 |
| A7V | 1000 | 150 | 30 |
| Renault FT | 1000 | 150 | 30 |
| St Chamond | 1000 | 150 | 30 |
| Путилов-Гарфорд | 1000 | 150 | 30 |
| **Броневики** | | | |
| Rolls-Royce | 1000 | 150 | 30 |
| Romfell | 1000 | 150 | 30 |
| Ehrhardt E-V/4 | 1000 | 150 | 30 |
| F.T. (Терни) | 1000 | 150 | 30 |
| Pierce-Arrow (зенитный) | 1000 | 150 | 30 |
| **Лёгкий транспорт** | | | |
| Benz с пулемётом | 500 | — | 30 |
| Mercedes 37/95 | 500 | — | 30 |
| Dodge | 500 | — | 30 |
| Мотоцикл NSU | 500 | — | 30 |
| Мотоцикл Harley | 500 | — | 30 |
| Лошадь | 500 | — | 30 |
| **Истребители** | | | |
| Sopwith Camel | 1000 | 150 | 185 |
| Fokker Dr.I | 1000 | 150 | 185 |
| Albatros D-III | 1000 | 150 | 185 |
| **Штурмовики** | | | |
| Bristol F2B | 1000 | 150 | 185 |
| Halberstadt CL.II | 1000 | 150 | 185 |
| Rumpler C.I | 1000 | 150 | 185 |
| Salmson 2 | 1000 | 150 | 185 |
| **Бомбардировщики** | | | |
| Gotha G.IV | 1000 | 150 | 185 |
| Caproni Ca.5 | 1000 | 150 | 185 |
| Airco DH.10 | 1000 | 150 | 185 |
| Hansa-Brandenburg G.I | 1000 | 150 | 185 |
| Илья Муромец | 1250 | 150 | 231,25 |
| **Корабли** | | | |
| Торпедный катер MAS | 1000 | — | 30 |
| Y-Lighter | 1000 | — | 30 |
| Эсминец HMS Lance | 2000 | 300 | 30 |
| Дирижабль Astra-Torres | 2000 | — | 30 |
| **Бегемоты** | | | |
| Бронепоезд | 15000 | — | 30 |
| Дирижабль L30 | 100000 | — | 30 |
| Линкор Iron Duke | 100000 | — | 30 |
| Char 2C | 20000 | — | 30 |
| Поезд «Генерал Довбор» | 5000 | — | 30 |
| **Стационарные** | | | |
| Полевая пушка FK 96 | 2000 | 1000 | 30 |
| Зенитка QF 1 | 800 | 400 | 30 |
| Пушка BL 9 | 1500 | — | 30 |
| Крепостная башня | 2000 | 1000 | 30 |
| Береговая пушка | 800 | 400 | 30 |
| Дагу (береговое орудие) | 2000 | 1000 | 30 |
| Пулемёт Vickers | 400 | — | 30 |
| Пушка Becker | 400 | — | 30 |
| Аэростат (корзина) | 400 | — | 30 |

## Двигатель

Максимальной скорости одним числом у техники нет (`MaxGroundSpeed=0`): её дают вместе мощность, кривая момента, передачи, масса и сопротивление.

| Техника | Мощность (`EnginePowerMultiplier`) | Тяга (`ForceMagnitudeMultiplier`) | Масса | Передачи (`ForwardGearRatios`) | Поворот: разгон / затухание, с |
|---|---:|---:|---:|---|---|
| **Танки** | | | | | |
| Mark V | 1,2 | — | 10000 | 11,25 · 6,875 | 0,08 / 0,22 |
| A7V | 1,2 | — | 10000 | 11,25 · 6,875 | 0,08 / 0,22 |
| Renault FT | 0,22 | — | 2500 | 5,527 · 4,62 | — |
| St Chamond | 1 | — | 10000 | 7,05 · 2 | 0,08 / 0,22 |
| Путилов-Гарфорд | 2 | — | 8000 | 4,2 · 3,975 · 3,75 · 3,525 · 3,3 | 0,3 / 0,4 |
| **Броневики** | | | | | |
| Rolls-Royce | 1,2 | — | 4700 | 4,2 · 3,3 · 2,55 · 1,85 | 0,3 / 0,4 |
| Romfell | 1,2 | — | 4700 | 4,2 · 3,3 · 2,55 · 1,98 | 0,3 / 0,4 |
| Ehrhardt E-V/4 | 1,2 | — | 4700 | 4,2 · 3,3 · 2,55 · 2,05 | 0,3 / 0,4 |
| F.T. (Терни) | 0,9 | — | 4700 | 4,25 · 3,35 · 2,6 · 2,2 | 0,3 / 0,4 |
| Pierce-Arrow (зенитный) | 1,2 | — | 6000 | 4,2 · 3,3 · 2,75 | 0,3 / 0,4 |
| **Лёгкий транспорт** | | | | | |
| Benz с пулемётом | 1,6 | — | 1000 | 3,5 · 2,5 · 1,65 · 1,38 | 0,4 / 0,65 |
| Mercedes 37/95 | 1,6 | — | 1000 | 3,5 · 2,5 · 1,65 · 1,25 | 0,4 / 0,65 |
| Dodge | 1,6 | — | 1000 | 3,5 · 2,5 · 1,65 · 1,25 | 0,4 / 0,65 |
| Мотоцикл NSU | 2,145 | — | 220 | 7,5 · 4,95 · 3,7 · 2,8 · 2,05 | 0,2 / 0,4 |
| Мотоцикл Harley | 2,145 | — | 220 | 7,5 · 4,95 · 3,7 · 2,8 · 2,05 | 0,2 / 0,4 |
| Лошадь | — | — | 350 | — | — |
| **Истребители** | | | | | |
| Sopwith Camel | — | 100 | 550 | 1 | — |
| Fokker Dr.I | — | 100 | 550 | 1 | — |
| Albatros D-III | — | 100 | 550 | 1 | — |
| **Штурмовики** | | | | | |
| Bristol F2B | — | 25 | 1200 | 1 | — |
| Halberstadt CL.II | — | 25 | 1200 | 1 | — |
| Rumpler C.I | — | 25 | 1200 | 1 | — |
| Salmson 2 | — | 25 | 1200 | 1 | — |
| **Бомбардировщики** | | | | | |
| Gotha G.IV | — | 2 × 30 | 3000 | 6 | — |
| Caproni Ca.5 | — | 2 × 30 | 3000 | 6 | — |
| Airco DH.10 | — | 2 × 30 | 3000 | 6 | — |
| Hansa-Brandenburg G.I | — | 2 × 30 | 3000 | 6 | — |
| Илья Муромец | — | 4 × 30 | 3000 | 6 | — |
| **Корабли** | | | | | |
| Торпедный катер MAS | — | 30 | 5000 | 1,3 | 0,2 / 0,4 |
| Y-Lighter | — | 27 | 5000 | 1,3 | 0,2 / 0,4 |
| Эсминец HMS Lance | — | 37 | 10000 | 1,3 | 0,8 / 1,6 |
| Дирижабль Astra-Torres | — | 2 × 200 | 8000 | 1,3 | — |
| **Бегемоты** | | | | | |
| Бронепоезд | — | — | 5000 | — | — |
| Дирижабль L30 | — | 35 + 350 (винт) | 10000 | 6,5 | 1,2 / 1,2 |
| Линкор Iron Duke | — | 100 | 100000 | 1 | 2 / 2 |
| Char 2C | 1,2 | — | 25000 | 25 | 0,08 / 0,22 |
| Поезд «Генерал Довбор» | — | — | 5000 | — | — |

## Оружие с перезарядкой

Числа первого режима стрельбы в файле. Темп в выстрелах в минуту, перезарядка в секундах.

| Файл | Темп | Магазин | Перезарядка | Как | У кого |
|---|---:|---:|---:|---|---|
| `10kg_Bomb_Firing` | 2000 | 16 | 15 | весь сразу | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I и ещё 1 |
| `10kg_Bomb_Firing_x8` | 1000 | 8 | 15 | весь сразу | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `10kg_Bomb_WP_Firing` | 1100 | 9 | 15 | весь сразу | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I |
| `125kg_Bomb_Firing_x2` | 200 | 2 | 15 | весь сразу | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I |
| `250kg_Bomb_Firing` | 150 | 2 | 15 | весь сразу | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I и ещё 1 |
| `250kg_Bomb_Firing_x4` | 150 | 4 | 15 | весь сразу | Дирижабль Astra-Torres |
| `50kg_Bomb_HE_Firing` | 400 | 4 | 15 | весь сразу | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I |
| `50kg_Bomb_HE_Firing_x2` | 400 | 2 | 15 | весь сразу | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `5xHE_Bomb_Firing` | 150 | 5 | 3 | по одному | Илья Муромец |
| `5xSmoke_Bomb_Firing` | 150 | 5 | 3 | по одному | Илья Муромец |
| `A7V_AT_Shell_Firing` | 60 | 6 | 3 | по одному | A7V |
| `A7V_CA_Shell_Firing` | 60 | 6 | 3 | по одному | A7V |
| `A7V_HE_Shell_Firing` | 60 | 6 | 3 | по одному | A7V |
| `Aerial_NavalMine_Firing` | 60 | 3 | 15 | весь сразу | Дирижабль Astra-Torres |
| `Airplane_37mmCannon_Firing` | 239 | 5 | 2,25 | по одному | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `Airplane_HMG_Firing_Incendiary` | 960 | 15 | 7,5 | весь сразу | Sopwith Camel, Fokker Dr.I, Albatros D-III |
| `ArmoredTrain_Artillery_Firing` | 120 | 1 | 7,592 | весь сразу | Бронепоезд |
| `ArmoredTrain_Cannon_HE_Firing` | 20 | 6 | 4,5 | по одному | Бронепоезд |
| `Bomber_Torpedo_Firing` | 150 | 1 | 15 | весь сразу | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I |
| `Char2C_Shell_Firing` | 120 | 1 | 4 | весь сразу | Char 2C |
| `Cluster_Bomb_Firing` | 150 | 5 | 10 | по одному | Илья Муромец |
| `Cluster_Bomb_Firing_Incendiary` | 150 | 5 | 3 | по одному | Илья Муромец |
| `CoastalAirship_76mmAP_Firing` | 900 | 1 | 3,75 | весь сразу | Дирижабль Astra-Torres |
| `CoastalAirship_76mmHE_Firing` | 900 | 1 | 3,75 | весь сразу | Дирижабль Astra-Torres |
| `Dreadnought_Shell_Firing` | 120 | 1 | 15 | весь сразу | Линкор Iron Duke |
| `Dreadnought_Shell_Firing_CoastalGun` | 120 | 1 | 7,592 | весь сразу | Дагу (береговое орудие) |
| `Dreadnought_Shell_Firing_Gun2` | 120 | 1 | 15 | весь сразу | Линкор Iron Duke |
| `Dreadnought_Shell_Firing_Gun3` | 120 | 1 | 15 | весь сразу | Линкор Iron Duke |
| `Dreadnought_Shell_Firing_Gun4` | 120 | 1 | 15 | весь сразу | Линкор Iron Duke |
| `Dreadnought_Shell_Firing_UIData` | 120 | 4 | 15 | весь сразу | Линкор Iron Duke |
| `DreadnoughtSupport_Firing_Dummy` | 120 | 1 | 30 | весь сразу | Эсминец HMS Lance, Дирижабль Astra-Torres |
| `FieldGun_Shell_Firing` | 120 | 1 | 4 | весь сразу | Полевая пушка FK 96 |
| `FortressTurret_Shell_Firing` | 550 | 1 | 4,75 | весь сразу | Крепостная башня |
| `FortressTurret_Shell_Firing_UI_Data` | 550 | 2 | 4,75 | весь сразу | Крепостная башня |
| `FRA_FT-17_20mm_CA_Firing` | 359 | 15 | 3,75 | весь сразу | Renault FT |
| `FRA_FT-17_20mm_HE_Firing` | 359 | 15 | 3,75 | весь сразу | Mark V, A7V, Renault FT |
| `FRA_FT-17_37mm_CA_Firing` | 60 | 5 | 3 | по одному | Renault FT |
| `FRA_FT-17_37mm_HE_Firing` | 60 | 5 | 3 | по одному | Renault FT |
| `FRA_FT-17_75mm_HE_Firing` | 20 | 4 | 5 | по одному | Renault FT |
| `FRA_Saint-Chamond_75mm_Case_Firing` | 60 | 6 | 3 | по одному | St Chamond |
| `FRA_Saint-Chamond_75mm_HE_Delayed_Fuse_Firing` | 60 | 6 | 3 | по одному | St Chamond |
| `FRA_Saint-Chamond_75mm_HE_LV_Gas_Firing` | 60 | 6 | 3 | по одному | St Chamond |
| `FRA_Train_37mm_HE_Firing` | 120 | 1 | 0,25 | весь сразу | Поезд «Генерал Довбор» |
| `GBR_BL9_Artillery_Firing` | 40 | 1 | 10 | весь сразу | Пушка BL 9 |
| `GBR_BL9_Mortar_Gas` | 40 | 1 | 10 | весь сразу | Пушка BL 9 |
| `GBR_BL9_Mortar_Smoke` | 40 | 1 | 10 | весь сразу | Пушка BL 9 |
| `GBR_MarkV_Mortar_Airburst` | 30 | 4 | 4 | по одному | Mark V |
| `GBR_MarkV_Mortar_Gas` | 550 | 1 | 25 | весь сразу | Mark V |
| `GBR_MarkV_Mortar_HE` | 550 | 1 | 15 | по одному | Mark V |
| `GBR_MarkV_Mortar_Smoke` | 40 | 2 | 10 | весь сразу | Mark V |
| `GBR_MarkV_Sponson_Firing` | 60 | 6 | 3 | по одному | Mark V |
| `GBR_MarkV_Sponson_Firing_AT` | 60 | 6 | 3 | по одному | Mark V |
| `GBR_MarkV_Sponson_Firing_Case` | 60 | 6 | 3 | по одному | Mark V |
| `HMG_Firing_Stationary_SP_AI` | 400 | ∞ | 3 | весь сразу | Пулемёт Vickers |
| `HMG_Firing_Stationary_SP_AI_TotalWar` | 400 | ∞ | 3 | весь сразу | Аэростат (корзина) |
| `Horse_Firing_Ammo_Pouch` | 550 | 1 | 6 | весь сразу | Лошадь |
| `Horse_Firing_AT_Grenade` | 550 | 2 | 3 | весь сразу | Лошадь |
| `Horse_Firing_Bandages` | 550 | 1 | 6 | весь сразу | Лошадь |
| `Horse_Firing_Lance` | 160 | ∞ | 0 | весь сразу | Лошадь |
| `Horse_Firing_Saber` | 160 | ∞ | 0 | весь сразу | Лошадь |
| `Horse_Firing_Winchester_1895` | 900 | 5 | 1,567 | по одному | Лошадь |
| `Le_Prieur_Rockets` | 250 | 8 | 15 | весь сразу | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `MarkV_Tankgewehr_Firing` | 320 | 1 | 3,23 | по одному | Mark V |
| `NavalMinelayer_Firing_Dummy` | 120 | 1 | 40 | весь сразу | Эсминец HMS Lance |
| `PierceArrow_Mortar_Gas` | 40 | 1 | 25 | весь сразу | Pierce-Arrow (зенитный) |
| `PierceArrow_Mortar_Heavy` | 30 | 4 | 4 | по одному | Pierce-Arrow (зенитный) |
| `PierceArrow_Mortar_Smoke` | 40 | 1 | 10 | весь сразу | Pierce-Arrow (зенитный) |
| `PutilovGarford_AP_Shell_Firing` | 60 | 6 | 3 | по одному | Путилов-Гарфорд |
| `PutilovGarford_HE_Shell_Firing` | 60 | 6 | 3 | по одному | Путилов-Гарфорд |
| `PutilovGarford_Shrapnel_Shell_Firing` | 60 | 6 | 3 | по одному | Путилов-Гарфорд |
| `QF13pdr_Firing` | 30 | 6 | 4 | по одному | Pierce-Arrow (зенитный) |
| `QF4in_Firing` | 30 | 10 | 4 | по одному | Эсминец HMS Lance |
| `Ranken_Darts_Firing` | 800 | 4 | 15 | весь сразу | Sopwith Camel, Fokker Dr.I, Albatros D-III |
| `Scout_Le_Prieur_Rockets` | 250 | 6 | 15 | весь сразу | Sopwith Camel, Fokker Dr.I, Albatros D-III |
| `SK45Gun_Firing` | 550 | 1 | 4,75 | весь сразу | Береговая пушка |
| `StChamond_HE_Shell_Firing` | 60 | 6 | 3 | по одному | St Chamond |
| `StChamond_HighVelocity_HE_Shell_Firing` | 60 | 6 | 3 | по одному | St Chamond |
| `SupplyDrop_Firing` | 800 | 1 | 30 | весь сразу | Илья Муромец |
| `Torpedo_Firing` | 120 | 2 | 12 | весь сразу | Торпедный катер MAS |
| `Torpedo_Firing_Destroyer` | 120 | 2 | 12 | весь сразу | Эсминец HMS Lance |
| `Zeppelin_Bomb_Firing` | 40 | 3 | 5 | по одному | Дирижабль L30 |

## Оружие с перегревом

«Очередь до перегрева» посчитана как 1 / `HeatPerBullet`, без учёта остывания во время стрельбы.

| Файл | Темп | Нагрев за выстрел | Очередь до перегрева, ≈ | Остывание в секунду | Штраф, с | У кого |
|---|---:|---:|---:|---:|---:|---|
| `AA_Prototype_Firing` | 200 | 0,04 | 25 | 0,4 | 1,5 | Эсминец HMS Lance, Дирижабль Astra-Torres, Зенитка QF 1 |
| `AA_Prototype_Firing_Duke` | 200 | 0,04 | 25 | 0,4 | 1,5 | Линкор Iron Duke |
| `Airplane_20mmBecker_Firing` | 400 | 0,04 | 25 | 0,4 | 0,3 | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `Airplane_20mmBecker_Firing_Boat` | 400 | 0,04 | 25 | 0,4 | 0,3 | Торпедный катер MAS |
| `Airplane_20mmBecker_Firing_Bomber` | 400 | 0,035 | 29 | 0,4 | 0,3 | Gotha G.IV, Caproni Ca.5, Airco DH.10, Hansa-Brandenburg G.I и ещё 2 |
| `Airplane_20mmBecker_Firing_Heavy` | 400 | 0,04 | 25 | 0,4 | 0,3 | Илья Муромец |
| `Airplane_20mmBecker_Firing_Stationary` | 400 | 0,035 | 29 | 0,4 | 0,3 | Пушка Becker |
| `Airplane_20mmBecker_Firing_Zeppelin` | 400 | 0,04 | 25 | 0,4 | 0,3 | Дирижабль L30 |
| `Airplane_Gunner_HMG_Firing` | 600 | 0,015 | 67 | 0,4 | 0,3 | Bristol F2B, Salmson 2, Gotha G.IV, Caproni Ca.5 и ещё 3 |
| `Airplane_Gunner_HMG_Firing_GER` | 600 | 0,015 | 67 | 0,4 | 0,3 | Halberstadt CL.II, Rumpler C.I |
| `Airplane_HMG_Firing` | 480 | 0,03 | 33 | 0,4 | 0,3 | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `Airplane_HMG_Firing_Twin` | 960 | 0,013 | 80 | 0,4 | 0,3 | Sopwith Camel, Fokker Dr.I, Albatros D-III |
| `Airplane_HMG_TuF_Firing` | 380 | 0,03 | 33 | 0,4 | 0,3 | Bristol F2B, Halberstadt CL.II, Rumpler C.I, Salmson 2 |
| `Airplane_HMG_TuF_Firing_Twin` | 760 | 0,015 | 67 | 0,4 | 0,3 | Sopwith Camel, Fokker Dr.I, Albatros D-III |
| `Airplane_LMG_Firing` | 600 | 0,056 | 18 | 0,4 | 0,3 | Bristol F2B |
| `ArmoredTrain_AntiAircraft_HE_Firing` | 200 | 0,18 | 6 | 0,4 | 0,3 | Бронепоезд |
| `ArmoredTrain_AutoCannon_HE_Firing` | 400 | 0,1 | 10 | 0,4 | 0,4 | Бронепоезд |
| `Char2c_Becker_Firing` | 400 | 0,1 | 10 | 0,4 | 0,4 | Char 2C |
| `HMG_Firing_ArmoredCar` | 480 | 0,08 | 12 | 0,4 | 0,5 | A7V, Путилов-Гарфорд, Rolls-Royce, Romfell и ещё 2 |
| `HMG_Firing_ArmoredCar_NoSFX` | 480 | 0,08 | 12 | 0,4 | 0,5 | A7V |
| `HMG_Firing_FT-17` | 480 | 0,065 | 15 | 0,4 | 0,5 | Renault FT |
| `HMG_Firing_Open` | 480 | 0,06 | 17 | 0,4 | 0,5 | Benz с пулемётом, Mercedes 37/95, Dodge |
| `HMG_Firing_PierceArrow` | 480 | 0,08 | 12 | 0,4 | 0,5 | Pierce-Arrow (зенитный) |
| `HMG_Firing_Stationary` | 480 | 0,06 | 17 | 0,4 | 0,5 | Бронепоезд, Поезд «Генерал Довбор» |
| `HMG_Firing_Stationary_NoShield` | 480 | 0,06 | 17 | 0,4 | 0,5 | Пулемёт Vickers |
| `HMG_Firing_StCharmond` | 480 | 0,08 | 12 | 0,4 | 0,5 | St Chamond, Char 2C |
| `HMG_Firing_Zeppelin_Bottom` | 480 | 0,07 | 14 | 0,4 | 0,5 | Торпедный катер MAS, Y-Lighter |
| `HMG_Firing_Zeppelin_Top` | 480 | 0,07 | 14 | 0,4 | 0,5 | Дирижабль L30 |
| `LMG_Firing_FT-17` | 599 | 0,056 | 18 | 0,4 | 0,3 | Renault FT |
| `LMG_Firing_MarkV` | 599 | 0,056 | 18 | 0,4 | 0,3 | Mark V |
| `LMG_Firing_PierceArrow` | 599 | 0,056 | 18 | 0,4 | 0,3 | Pierce-Arrow (зенитный) |
| `LMG_Firing_PortGun` | 599 | 0,056 | 18 | 0,4 | 0,3 | Rolls-Royce, Romfell, Ehrhardt E-V/4, F.T. (Терни) |
| `MarkV_Flamethrower_Firing` | 450 | 0,06 | 17 | 0,36 | 0,65 | A7V |
| `PierceArrow_QF1pdr_Firing` | 200 | 0,18 | 6 | 0,4 | 0,3 | Pierce-Arrow (зенитный) |

## Способности

Кулдаун способности это `ReloadTime` её файла в `Gameplay/Vehicles/common/EquipmentData`. Файлы общие: одна правка меняет способность у всей техники, где она есть.

| Файл | Кулдаун, с | Зарядов | У кого |
|---|---:|---:|---|
| `Vehicle_Equipment_1_EmergencyRepair_Trigger` | 30 | 1 | Mark V, A7V, Renault FT, St Chamond и ещё 9 |
| `Vehicle_Equipment_1_Flare_Deploy` | 20 | 2 | Sopwith Camel, Fokker Dr.I, Albatros D-III, Bristol F2B и ещё 3 |
| `Vehicle_Equipment_1_SpeedBoost_Trigger` | 15 | 1 | Sopwith Camel, Fokker Dr.I, Albatros D-III, Bristol F2B и ещё 3 |
| `Vehicle_Equipment_1_SpottingCamera_Trigger` | 15 | 1 | St Chamond, Bristol F2B, Halberstadt CL.II, Rumpler C.I и ещё 7 |
| `Vehicle_Equipment_1_TrackRepair_Trigger` | 15 | 1 | Mark V, A7V, Renault FT, St Chamond |
| `Vehicle_Equipment_1_Universal_Trigger` | 10 | 1 | Путилов-Гарфорд |
| `Vehicle_Equipment_1_WingRepair_Trigger` | 15 | 1 | Sopwith Camel, Fokker Dr.I, Albatros D-III, Bristol F2B и ещё 7 |
| `Vehicle_Equipment_2_AmmoCrate_Deploy` | 10 | 1 | Mark V, A7V, Renault FT, Путилов-Гарфорд |
| `Vehicle_Equipment_2_EmergencyRepair_Trigger` | 30 | 1 | Путилов-Гарфорд |
| `Vehicle_Equipment_2_Gas_Deploy` | 25 | 1 | Mark V, A7V, Renault FT, St Chamond |
| `Vehicle_Equipment_2_MedicBag_Deploy` | 10 | 1 | Mark V, A7V, Renault FT, Путилов-Гарфорд |
| `Vehicle_Equipment_2_Mine_Deploy` | 30 | 3 | A7V, Renault FT, Путилов-Гарфорд, Pierce-Arrow (зенитный) |
| `Vehicle_Equipment_2_SelfDestruct_Trigger` | 3,6 | 1 | Mark V, A7V, Renault FT |
| `Vehicle_Equipment_2_Smoke_Deploy` | 32 | 1 | Mark V, A7V, Renault FT, St Chamond и ещё 1 |
