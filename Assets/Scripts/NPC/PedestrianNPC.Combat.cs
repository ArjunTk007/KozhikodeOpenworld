using System.Collections.Generic;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.NPC
{
    /// <summary>
    /// GTA-style situational fight-or-flee AI for pedestrians.
    /// NPCs weigh their bravery trait, the player's weapon, health, and the provocation
    /// (getting punched, bumped/nudged, witnessing a brawl, or nearby carjacking) to either
    /// panic and flee or square up, chase, and throw punches back (capped at 3 concurrent fighters).
    /// </summary>
    public partial class PedestrianNPC
    {
        private const int MaxActiveFighters = 3;
        private static readonly HashSet<PedestrianNPC> ActiveFighters = new HashSet<PedestrianNPC>();
        private static AudioClip _npcPunchClip;

        [Header("GTA Situational Fighting")]
        [SerializeField, Range(0f, 1f)] private float fightSpeedMultiplier = 2.05f;
        [SerializeField, Min(0.8f)] private float punchRange = 1.80f;
        [SerializeField, Min(1f)] private float punchDamage = 8f;
        [SerializeField, Min(0.4f)] private float punchCooldownMin = 1.05f;
        [SerializeField, Min(0.6f)] private float punchCooldownMax = 1.55f;
        [SerializeField, Min(8f)] private float maxFightChaseDistance = 26f;
        [SerializeField, Min(4f)] private float maxFightDuration = 24f;

        private float _bravery;
        private float lastShove;
        private bool _isFighting;
        private float _fightTimer;
        private float _nextPunchTime;
        private float _punchAnimTimer;
        private int _punchArmSign = 1;
        private bool _punchHitApplied;
        private float _strafeSign = 1f;
        private float _lastWitnessCheckTime = -10f;
        private DamageableTarget _selfDamageTarget;

        public bool IsFighting => _isFighting;

        private void InitCombatState()
        {
            StopFighting();
            // ~38% timid (always flee), ~42% normal (fight if provoked unarmed), ~20% tough (brawl readily).
            lastShove = -20f;
            _bravery = UnityEngine.Random.value;
            _strafeSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            _fightTimer = 0f;
            _punchAnimTimer = 0f;
            _punchHitApplied = false;
            _lastWitnessCheckTime = -10f;
            if (_selfDamageTarget == null) _selfDamageTarget = GetComponent<DamageableTarget>();
        }

        /// <summary>
        /// Called when the player hits this NPC without killing them (punch, bump, or grazing shot).
        /// </summary>
        public void OnProvokedByPlayer(float damageAmount, bool isPlayerArmed)
        {
            if (_knockedDown) return;

            Transform playerTr = GetPlayerTransform();
            if (playerTr == null) return;

            if (_isFighting)
            {
                // Low HP + armed player makes non-tough NPCs break and flee!
                if (_selfDamageTarget != null && _selfDamageTarget.HealthNormalized < 0.28f && _bravery < 0.72f)
                {
                    SwitchToFlee(playerTr.position);
                    return;
                }
                _fightTimer = 0f; // Re-engage anger timer when hit again.
                return;
            }

            float fightChance = isPlayerArmed ? 0.16f : 0.72f;
            if (damageAmount >= 25f && isPlayerArmed) fightChance = 0.08f;

            bool wantsFight = (_bravery >= (1f - fightChance)) && ActiveFighters.Count < MaxActiveFighters;
            if (wantsFight)
            {
                StartFighting();
                NotifyNearbyBystandersOfFight(transform.position, playerTr.position, isPlayerArmed);
            }
            else
            {
                SwitchToFlee(playerTr.position);
            }
        }

        /// <summary>
        /// Called when the player steals/enters a vehicle right next to pedestrians (carjack brawl).
        /// </summary>
        public static void NotifyVehicleHijack(Vector3 vehiclePos, float radius = 9.5f)
        {
            float rSq = radius * radius;
            Transform playerTr = GetPlayerTransformStatic();
            bool armed = IsPlayerArmedStatic();

            PedestrianNPC[] all = FindObjectsByType<PedestrianNPC>(FindObjectsSortMode.None);
            foreach (PedestrianNPC npc in all)
            {
                if (npc == null || npc._knockedDown || npc._isFighting || npc._panicTimer > 0f) continue;
                Vector3 d = npc.transform.position - vehiclePos;
                d.y = 0f;
                if (d.sqrMagnitude > rSq) continue;

                // ~45% of nearby pedestrians confront unarmed thieves; most flee if player holds a gun.
                float chance = armed ? 0.12f : 0.45f;
                if (npc._bravery >= (1f - chance) && ActiveFighters.Count < MaxActiveFighters)
                {
                    npc.StartFighting();
                }
                else if (playerTr != null && npc._bravery < 0.35f)
                {
                    npc.SwitchToFlee(vehiclePos);
                }
            }
        }

        private static void NotifyNearbyBystandersOfFight(Vector3 fightPos, Vector3 playerPos, bool playerArmed)
        {
            const float radiusSq = 12f * 12f;
            PedestrianNPC[] all = FindObjectsByType<PedestrianNPC>(FindObjectsSortMode.None);
            foreach (PedestrianNPC npc in all)
            {
                if (npc == null || npc._knockedDown || npc._isFighting || npc._panicTimer > 0f) continue;
                Vector3 d = npc.transform.position - fightPos;
                d.y = 0f;
                if (d.sqrMagnitude > radiusSq || d.sqrMagnitude < 0.01f) continue;

                // Tough buddies (~22%) jump in to help; timid bystanders scatter!
                if (!playerArmed && npc._bravery > 0.78f && ActiveFighters.Count < MaxActiveFighters)
                {
                    npc.StartFighting();
                }
                else if (npc._bravery < 0.42f)
                {
                    npc.SwitchToFlee(playerPos);
                }
            }
        }

        private void StartFighting()
        {
            if (_knockedDown) return;
            _panicTimer = 0f;
            _isFighting = true;
            _fightTimer = 0f;
            _punchAnimTimer = 0f;
            _punchHitApplied = false;
            _nextPunchTime = Time.time + UnityEngine.Random.Range(0.45f, 0.85f);
            ActiveFighters.Add(this);
        }

        private void StopFighting()
        {
            if (_isFighting)
            {
                _isFighting = false;
                ActiveFighters.Remove(this);
            }
        }

        private void SwitchToFlee(Vector3 threatPos)
        {
            StopFighting();
            Vector3 away = transform.position - threatPos;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            _fleeDir = away.normalized;
            _panicTimer = panicDuration;
        }

        private bool TickFighting(float dt)
        {
            if (!_isFighting) return false;

            Transform playerTr = GetPlayerTransform();
            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
            if (playerTr == null || (stats != null && stats.IsIncapacitated))
            {
                StopFighting();
                return false;
            }

            _fightTimer += dt;
            Vector3 toPlayer = playerTr.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            // Give up if player escapes far away or fight goes on too long.
            if (dist > maxFightChaseDistance || _fightTimer > maxFightDuration)
            {
                StopFighting();
                return false;
            }

            // If player pulls a gun and aims at this NPC mid-brawl, most pedestrians back down & flee!
            if (Time.time - _lastWitnessCheckTime > 0.35f)
            {
                _lastWitnessCheckTime = Time.time;
                if (IsPlayerAimingGunAt(playerTr, transform.position) && _bravery < 0.80f)
                {
                    SwitchToFlee(playerTr.position);
                    return false;
                }
                if (_selfDamageTarget != null && _selfDamageTarget.HealthNormalized < 0.28f && _bravery < 0.68f)
                {
                    SwitchToFlee(playerTr.position);
                    return false;
                }
            }

            Vector3 dir = dist > 0.01f ? toPlayer / dist : transform.forward;
            _desiredTurnSpeed = turnSpeed * 2.1f;

            // Handle active punch swing animation & damage timing.
            if (_punchAnimTimer > 0f)
            {
                _punchAnimTimer -= dt;
                float swingPhase = 1f - Mathf.Clamp01(_punchAnimTimer / 0.36f);
                _hasMoveIntent = true;
                _desiredMoveDir = dir;
                _desiredMoveSpeed = dist > 1.15f ? walkSpeed * 0.9f : 0f;

                if (!_punchHitApplied && swingPhase >= 0.45f)
                {
                    _punchHitApplied = true;
                    if (dist <= punchRange + 0.35f && stats != null && !stats.IsIncapacitated)
                    {
                        stats.ApplyDamage(punchDamage);
                        PlayNpcPunchSound(playerTr.position);
                    }
                }

                ApplyPunchPose(swingPhase);
                return true;
            }

            // Closing distance vs circling at boxing range.
            if (dist > punchRange * 0.92f)
            {
                // Slight lateral spread when multiple NPCs rush the player together.
                Vector3 right = Vector3.Cross(Vector3.up, dir);
                Vector3 chaseDir = (ActiveFighters.Count > 1 && dist < 4.5f)
                    ? (dir + right * (_strafeSign * 0.28f)).normalized
                    : dir;
                _hasMoveIntent = true;
                _desiredMoveDir = chaseDir;
                _desiredMoveSpeed = walkSpeed * fightSpeedMultiplier;
                AnimateWalkLimbs(dt * 1.85f);
                ApplyGuardArms();
            }
            else
            {
                Vector3 right = Vector3.Cross(Vector3.up, dir);
                _hasMoveIntent = true;
                _desiredMoveDir = (dir * 0.15f + right * (_strafeSign * 0.65f)).normalized;
                _desiredMoveSpeed = walkSpeed * 0.72f;
                AnimateWalkLimbs(dt * 0.7f);
                ApplyGuardArms();

                if (Time.time >= _nextPunchTime)
                {
                    _nextPunchTime = Time.time + UnityEngine.Random.Range(punchCooldownMin, punchCooldownMax);
                    _punchAnimTimer = 0.36f;
                    _punchHitApplied = false;
                    _punchArmSign = -_punchArmSign;
                }
            }

            return true;
        }

        private void ApplyGuardArms()
        {
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(-78f, 18f, -14f);
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(-84f, -18f, 14f);
        }

        private void ApplyPunchPose(float swingPhase)
        {
            float punchArc = Mathf.Sin(swingPhase * Mathf.PI);
            float strikeAngle = Mathf.Lerp(-82f, -112f, punchArc);
            if (_punchArmSign > 0)
            {
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(strikeAngle, -10f, 8f);
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(-68f, 20f, -16f);
            }
            else
            {
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(strikeAngle, 10f, -8f);
                if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(-68f, -20f, 16f);
            }
        }

        private bool ShouldFightFromGunshot(Vector3 shotPos)
        {
            // Only ~8% ultra-tough NPCs close enough (< 14m) rush a shooter; everyone else flees!
            if (_bravery < 0.92f || ActiveFighters.Count >= MaxActiveFighters) return false;
            Vector3 d = transform.position - shotPos;
            d.y = 0f;
            return d.sqrMagnitude <= 14f * 14f;
        }

        private void OnPlayerBumpedNpc(Collision collision)
        {
            var pc=collision.collider.GetComponentInParent<ThirdPersonPlayerController>();
            if (!pc || !pc.isActiveAndEnabled || !Calm || !OnPavement || collision.relativeVelocity.magnitude<3.2f) return;
            observer=pc.transform;
            RespondToShove(Time.time, HoldingWeapon(observer));
        }

        private void RespondToShove(float now,bool armed)
        {
            // Debounce overlapping contact points from one collision.
            float delay=now-lastShove;
            if (delay<1.15f) return;
            lastShove=now;
            if (armed || (delay<8 && _bravery<.38f))
            {
                ClearDailyActivity();
                _isRoleAnchored=false;
                SwitchToFlee(observer.position);
            }
            else if (delay<8 && _bravery>.72f && ActiveFighters.Count<MaxActiveFighters)
            {
                ClearDailyActivity();
                _isRoleAnchored=false;
                StartFighting();
            }
            else if (reactionEnd<=now || reaction!=2) React(2,1.35f);
        }

        private static Transform GetPlayerTransform() => GetPlayerTransformStatic();

        private static Transform GetPlayerTransformStatic()
        {
            if (PlayerStatsAndWanted.Instance != null) return PlayerStatsAndWanted.Instance.transform;
            ThirdPersonPlayerController pc = FindAnyObjectByType<ThirdPersonPlayerController>();
            return pc != null ? pc.transform : null;
        }

        private static bool IsPlayerArmedStatic()
        {
            PlayerCombatController combat = FindAnyObjectByType<PlayerCombatController>();
            return combat != null && combat.ActiveSlot != WeaponSlot.Fists;
        }

        private static bool IsPlayerAimingGunAt(Transform playerTr, Vector3 npcPos)
        {
            PlayerCombatController combat = playerTr.GetComponent<PlayerCombatController>();
            if (combat == null || !combat.IsAiming || combat.ActiveSlot == WeaponSlot.Fists) return false;
            Vector3 toNpc = npcPos - playerTr.position;
            toNpc.y = 0f;
            if (toNpc.sqrMagnitude > 18f * 18f || toNpc.sqrMagnitude < 0.01f) return false;
            return Vector3.Dot(playerTr.forward, toNpc.normalized) > 0.72f;
        }

        private static void PlayNpcPunchSound(Vector3 pos)
        {
            if (_npcPunchClip == null)
            {
                const int sr = 22050;
                int len = sr / 10;
                float[] data = new float[len];
                System.Random rng = new System.Random(818);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 44f);
                    float thud = Mathf.Sin(2f * Mathf.PI * 105f * t) * 0.65f;
                    float slap = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f;
                    data[i] = Mathf.Clamp((thud + slap) * env * 0.8f, -0.9f, 0.9f);
                }
                _npcPunchClip = AudioClip.Create("ProceduralNpcPunch", len, 1, sr, false);
                _npcPunchClip.SetData(data, 0);
            }
            AudioSource.PlayClipAtPoint(_npcPunchClip, pos, 0.65f);
        }
    }
}
