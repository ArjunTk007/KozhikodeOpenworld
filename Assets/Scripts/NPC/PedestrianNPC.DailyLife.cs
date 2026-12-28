using UnityEngine;
using KozhikodeOpenWorld.World;
using KozhikodeOpenWorld.Player;

namespace KozhikodeOpenWorld.NPC
{
    public enum NpcDailyActivity
    {
        None = 0,
        CheckPhone = 1,
        Chat = 2,
        BrowseShop = 3,
        WaitLookAround = 4,
        TeaMasterPour = 5,
        DrinkTea = 6,
        BakeryVendor = 7,
        SweepStreet = 8,
        BeachRelax = 9
    }

    /// <summary>
    /// Everyday GTA-style ambient life &amp; occupation behaviors for Kozhikode NPCs:
    /// tea masters pulling "meter chaya", customers sipping tea, bakery vendors, street sweepers,
    /// bus-stop commuters, chatting pairs, phone checkers, and shopfront browsers.
    /// Automatically drops into fight/flee reactions if provoked or near gunfire.
    /// </summary>
    public partial class PedestrianNPC
    {
        private NpcDailyActivity _activity = NpcDailyActivity.None;
        private bool _isRoleAnchored;
        private Vector3 _anchorFacing = Vector3.forward;
        private float _activityTimer;
        private float _nextSpontaneousActivityTime;
        private float _activityPhase;

        private GameObject _activeProp;
        private GameObject _activePropSecondary;
        private bool _hasCustomArmPose;
        private Quaternion _customArmUpperL = Quaternion.identity;
        private Quaternion _customArmUpperR = Quaternion.identity;
        private float _customElbowL = -18f;
        private float _customElbowR = -18f;

        private static Material _propSteelMat;
        private static Material _propTeaMat;
        private static Material _propPhoneMat;
        private static Material _propBroomMat;

        public NpcDailyActivity CurrentActivity => _activity;
        public bool IsRoleAnchored => _isRoleAnchored;

        private void InitDailyLifeState()
        {
            ClearDailyActivity();
            _isRoleAnchored = false;
            nextReaction=nextScan=nextPair=glanceUntil=reactionEnd=0;
            gaze=nod=smile=alert=0;
            _activityPhase = UnityEngine.Random.Range(0f, 12f);
            _nextSpontaneousActivityTime = Time.time + UnityEngine.Random.Range(4f, 13f);
        }

        /// <summary>
        /// Assigns a stationary living-world job (tea seller, customer, bakery vendor, sweeper, commuter, etc.).
        /// </summary>
        public void AssignRoleActivity(NpcDailyActivity activity, Vector3 facingDir)
        {
            ClearDailyActivity();
            _isRoleAnchored = true;
            _activity = activity;
            _activityTimer = 99999f;
            Vector3 f = new Vector3(facingDir.x, 0f, facingDir.z);
            _anchorFacing = f.sqrMagnitude > 0.001f ? f.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_anchorFacing, Vector3.up);
            SpawnPropForActivity(activity);
        }

        private void StartTemporaryActivity(NpcDailyActivity activity, float duration, Vector3 facingDir)
        {
            if (_isRoleAnchored || _isFighting || _panicTimer > 0f || _knockedDown) return;
            ClearDailyActivity();
            _activity = activity;
            _activityTimer = duration;

            Vector3 f = new Vector3(facingDir.x, 0f, facingDir.z);
            _anchorFacing = f.sqrMagnitude > 0.001f ? f.normalized : transform.forward;
            SpawnPropForActivity(activity);
        }

        public void ClearDailyActivity()
        {
            if (greetTarget==this) greetTarget=null;
            _activity = NpcDailyActivity.None;
            _activityTimer = 0f;
            EndPair();
            _hasCustomArmPose = false;
            if (_activeProp != null)
            {
                Destroy(_activeProp);
                _activeProp = null;
            }
            if (_activePropSecondary != null)
            {
                Destroy(_activePropSecondary);
                _activePropSecondary = null;
            }
        }

        internal bool TryGetCustomArmPose(int sideIndex, out Quaternion upperRot, out float elbowAngle)
        {
            if (_isFighting)
            {
                upperRot = sideIndex == 0
                    ? (leftArmPivot != null ? leftArmPivot.localRotation : Quaternion.identity)
                    : (rightArmPivot != null ? rightArmPivot.localRotation : Quaternion.identity);
                elbowAngle = _punchAnimTimer > 0f
                    ? (sideIndex == (_punchArmSign > 0 ? 1 : 0) ? -22f : -88f)
                    : -94f;
                return true;
            }

            if (_panicTimer > 0f)
            {
                upperRot = Quaternion.Euler(-122f, 0f, sideIndex == 0 ? -18f : 18f);
                elbowAngle = -42f;
                return true;
            }

            if (_hasCustomArmPose)
            {
                upperRot = sideIndex == 0 ? _customArmUpperL : _customArmUpperR;
                elbowAngle = sideIndex == 0 ? _customElbowL : _customElbowR;
                return true;
            }

            upperRot = Quaternion.identity;
            elbowAngle = -17f;
            return false;
        }

        private bool TickDailyLife(float dt)
        {
            if (_isFighting || _panicTimer > 0f || _knockedDown)
            {
                if (_activity != NpcDailyActivity.None)
                {
                    ClearDailyActivity();
                    _isRoleAnchored = false;
                }
                return false;
            }

            if (TickSocial(dt)) return true;
            if (_panicTimer>0) return false;

            // Active role or spontaneous street activity.
            if (_activity != NpcDailyActivity.None)
            {
                if (!_isRoleAnchored)
                {
                    _activityTimer -= dt;
                    if (_activityTimer <= 0f)
                    {
                        ClearDailyActivity();
                        _nextSpontaneousActivityTime = Time.time + UnityEngine.Random.Range(10f, 22f);
                        return false;
                    }

                    if (_activity == NpcDailyActivity.Chat)
                    {
                        var pNpc = partner;
                        if (!pNpc || !pNpc.Calm || pNpc.partner!=this || (pNpc.transform.position-transform.position).sqrMagnitude>9)
                        {
                            ClearDailyActivity();
                            return false;
                        }
                        Vector3 look = partner.transform.position - transform.position;
                        look.y = 0f;
                        if (look.sqrMagnitude > 0.04f) _anchorFacing = look.normalized;
                    }
                }

                _hasMoveIntent = false;
                _desiredMoveDir = _anchorFacing;
                _desiredMoveSpeed = 0f;
                _desiredTurnSpeed = turnSpeed;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_anchorFacing, Vector3.up), dt * 6f);

                _activityPhase += dt;
                UpdateActivityPose(_activity, _activityPhase);
                return true;
            }

            // Ambient sidewalk NPCs occasionally pause to check phone, browse shopfronts, or chat in pairs.
            if (_kovoor && Time.time>=_nextSpontaneousActivityTime)
            {
                _nextSpontaneousActivityTime=Time.time+UnityEngine.Random.Range(.72f,1.45f);
                if (observer && (observer.position-transform.position).sqrMagnitude<1600 &&
                    Available && UnityEngine.Random.value<.62f && TryStartChatWithNearbyNpc()) return true;
            }
            else if (!_kovoor && !_isRoleAnchored && Time.time >= _nextSpontaneousActivityTime)
            {
                _nextSpontaneousActivityTime = Time.time + UnityEngine.Random.Range(9f, 18f);

                // Check for a nearby strolling pedestrian to briefly chat with.
                if (TryStartChatWithNearbyNpc())
                {
                    return true;
                }

                float roll = UnityEngine.Random.value;
                if (roll < 0.24f)
                {
                    StartTemporaryActivity(NpcDailyActivity.CheckPhone, UnityEngine.Random.Range(4.5f, 8.5f), transform.forward);
                    return true;
                }
                if (roll < 0.42f)
                {
                    Vector3 sideDir = UnityEngine.Random.value < 0.5f ? transform.right : -transform.right;
                    StartTemporaryActivity(NpcDailyActivity.BrowseShop, UnityEngine.Random.Range(3.5f, 6.5f), sideDir);
                    return true;
                }
                if (roll < 0.54f)
                {
                    StartTemporaryActivity(NpcDailyActivity.WaitLookAround, UnityEngine.Random.Range(3.5f, 6.5f), transform.forward);
                    return true;
                }
            }

            _hasCustomArmPose = false;
            return false;
        }

        // A pair shares one clock. Neither update order nor a slow frame can make both speak.
        private static readonly string[][] Exchanges =
        {
            new[]{"Is this the stop for Medical College?", "Yes. The next bus goes straight there.", "Good, I thought I'd missed it."},
            new[]{"Chaya?", "Only if you're buying.", "Fine. You're getting the pazham pori."},
            new[]{"You took the beach road yesterday?", "At sunset. Couldn't find a place to park.", "Next time we'll take the bus."},
            new[]{"Did you get the banana chips?", "Still warm. Here, try one.", "Save some for the others!"},
            new[]{"Heading to Mananchira?", "No, I'm getting off at Mavoor Road.", "I'll come that far with you."},
            new[]{"Didn't you bring an umbrella?", "I gave it to my sister this morning.", "Come on, we'll share mine."},
            new[]{"Where did you leave the bike?", "Behind the bakery, near the steps.", "I'll meet you there after tea."},
            new[]{"How was the match?", "We equalised right at the end.", "And I left five minutes early!"}
        };
        private static readonly string[] Greetings = {"Sukham alle? How's it going?", "Hey! Good to see you.", "Namaskaram!", "Hello! Off to town?", "Hey, all good?"};
        private static readonly string[] Warnings = {"Ayyo, watch it!", "Easy, there's room!", "Careful!", "Just let me pass."};
        private static readonly Collider[] Listeners = new Collider[32];
        private static readonly RaycastHit[] SightHits = new RaycastHit[12];
        private static Transform observer;
        private static int observerFrame=-1, lastTopic=-1;
        private static float retryObserver;
        private static PedestrianNPC greetTarget, captionOwner;
        private static int greetFrame=-1;
        private static float greetScore, nextGreeting, captionUntil;
        private static string caption;
        private PedestrianNPC partner;
        private float nextScan, nextPair, nextReaction, reactionEnd, chatStart, glanceUntil;
        private int topic, turnIndex, reaction;
        private bool opens;
        private Vector3 lookPoint;
        private float gaze, nod, smile, alert;
        internal float SocialYaw => gaze;
        internal float SocialNod => nod;
        internal float SocialSmile => smile;
        internal float SocialAlert => alert;
        private bool Calm => isActiveAndEnabled && !_knockedDown && !_isFighting && _panicTimer<=0;
        private bool OnPavement => !_kovoor || (!_crossing && _waitAt==0 &&
            KovoorStreet.Side(transform.position)*_side>5.72f &&
            (_zebra==0 || Mathf.Abs(KovoorStreet.Along(transform.position)-_zebra)>3));
        private bool Available => Calm && OnPavement && !_isRoleAnchored && !_toShelter &&
            _activity==NpcDailyActivity.None && Time.time>=nextPair && Time.time>=reactionEnd;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStreetDialogue()
        {
            observer=null;
            captionOwner=greetTarget=null;
            observerFrame=greetFrame=lastTopic=-1;
            nextGreeting=captionUntil=retryObserver=0;
        }

        private static Transform Observer()
        {
            if (observerFrame!=Time.frameCount)
            {
                observerFrame=Time.frameCount;
                if (PlayerStatsAndWanted.Instance) observer=PlayerStatsAndWanted.Instance.transform;
                else if (!observer && Time.time>=retryObserver)
                {
                    observer=GetPlayerTransform();
                    retryObserver=Time.time+1;
                }
            }
            return observer;
        }

        private bool CanSee(Transform target)
        {
            Vector3 origin=transform.position+Vector3.up*1.42f;
            Vector3 ray=target.position+Vector3.up*1.35f-origin;
            int count=Physics.RaycastNonAlloc(origin,ray.normalized,SightHits,ray.magnitude,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                Transform hit=SightHits[i].transform;
                if (!hit.IsChildOf(transform) && !hit.IsChildOf(target)) return false;
            }
            return count<SightHits.Length;
        }

        private void EndPair()
        {
            if (captionOwner==this) captionOwner=null;
            var other=partner;
            partner=null;
            if (!other) return;
            nextPair=Time.time+UnityEngine.Random.Range(21f,38f);
            if (other.partner==this) other.ClearDailyActivity();
        }

        private bool TryStartChatWithNearbyNpc()
        {
            if (!Available) return false;
            int n=Physics.OverlapSphereNonAlloc(transform.position+Vector3.up*.85f,2.25f,Listeners,~0,QueryTriggerInteraction.Ignore);
            for (int i=0;i<n;i++)
            {
                var other=Listeners[i].GetComponentInParent<PedestrianNPC>();
                if (!other || other==this || other._kovoor!=_kovoor || !other.Available) continue;
                if (_kovoor && other._side!=_side) continue;
                Vector3 d=other.transform.position-transform.position;
                if (Mathf.Abs(d.y)>.45f || d.sqrMagnitude<1.05f || d.sqrMagnitude>4.85f ||
                    Vector3.Dot(transform.forward,d.normalized)<-.28f || !CanSee(other.transform)) continue;
                int choice=UnityEngine.Random.Range(0,Exchanges.Length);
                if (choice==lastTopic) choice=(choice+1)%Exchanges.Length;
                lastTopic=choice;
                StartTemporaryActivity(NpcDailyActivity.Chat,8.55f,d);
                other.StartTemporaryActivity(NpcDailyActivity.Chat,8.55f,-d);
                partner=other;
                other.partner=this;
                opens=true;
                other.opens=false;
                topic=other.topic=choice;
                chatStart=other.chatStart=Time.time;
                turnIndex=other.turnIndex=-1;
                _hasMoveIntent=other._hasMoveIntent=false;
                ResetLimbPoses();
                other.ResetLimbPoses();
                return true;
            }
            return false;
        }

        private void Say(string line,float duration,bool direct)
        {
            if (!observer || (observer.position-transform.position).sqrMagnitude>81 || !CanSee(observer)) return;
            if (!direct && captionOwner && captionOwner!=this && Time.time<captionUntil) return;
            captionOwner=this;
            caption=line;
            captionUntil=Time.time+duration;
        }

        private void Converse()
        {
            float elapsed=Time.time-chatStart-.46f;
            int turn=Mathf.FloorToInt(elapsed/2.64f);
            float beat=elapsed-turn*2.64f;
            bool speaking=turn>=0 && turn<3 && (turn%2==0)==opens;
            if (speaking && turn!=turnIndex)
            {
                turnIndex=turn;
                Say(Exchanges[topic][turn],2.36f,false);
            }
            float envelope=Mathf.SmoothStep(0,1,beat*3)*Mathf.SmoothStep(1,0,(beat-1.7f)*1.6f);
            float emphasis=speaking ? envelope*(.7f+.3f*Mathf.Sin(beat*6+topic)) : 0;
            float right=(topic+turn)%2==0 ? emphasis : emphasis*.24f;
            float left=emphasis-right*.78f;
            _customArmUpperR=Quaternion.Euler(5-45*right,-6-12*right,6+13*right);
            _customArmUpperL=Quaternion.Euler(5-41*left,6+10*left,-6-14*left);
            _customElbowR=-17-56*right;
            _customElbowL=-17-51*left;
            nod=beat>1.38f && beat<2.35f && !speaking ? Mathf.Sin((beat-1.38f)*6.47f)*5 : emphasis*2;
            smile=Mathf.Lerp(smile,(topic==1 || topic==7 ? .77f : .29f)*envelope,Time.deltaTime*6);
        }

        internal static bool CanGreet => greetFrame==Time.frameCount && greetTarget && greetTarget.Calm &&
            Time.time>=nextGreeting && Time.timeScale>0;

        internal static string StreetLine()
        {
            if (Time.timeScale<=0) return null;
            var kb=UnityEngine.InputSystem.Keyboard.current;
            if (CanGreet && kb!=null && kb.yKey.wasPressedThisFrame)
            {
                nextGreeting=Time.time+2.7f;
                greetTarget.React(1,1.95f);
            }
            if (!captionOwner || !captionOwner.Calm || !observer || Time.time>=captionUntil ||
                (observer.position-captionOwner.transform.position).sqrMagnitude>100) return null;
            return caption;
        }

        private void React(int kind,float duration)
        {
            bool interrupted=partner;
            if (!_isRoleAnchored) ClearDailyActivity();
            reaction=kind;
            reactionEnd=glanceUntil=Time.time+duration;
            nextReaction=Time.time+UnityEngine.Random.Range(6f,11f);
            lookPoint=observer.position;
            if (kind==1)
                Say(interrupted ? "Hey! We were just catching up." :
                    _activity==NpcDailyActivity.TeaMasterPour ? "Chaya? One or two?" :
                    _activity==NpcDailyActivity.BakeryVendor ? "Fresh buns just came in." :
                    Greetings[UnityEngine.Random.Range(0,Greetings.Length)],duration,true);
            if (kind==2) Say(Warnings[UnityEngine.Random.Range(0,Warnings.Length)],duration,false);
        }


        private bool TickSocial(float dt)
        {
            Transform player=Observer();
            nod=0;
            alert=Mathf.MoveTowards(alert,0,dt*1.8f);
            if (!partner) smile=Mathf.MoveTowards(smile,0,dt*1.6f);
            float now=Time.time;
            if (!player || dt<=0) return false;
            Vector3 delta=player.position-transform.position;
            float dist=delta.sqrMagnitude;
            delta.y=0;
            if (dist<100 && player.TryGetComponent<ThirdPersonPlayerController>(out var pc) && pc.isActiveAndEnabled)
            {
                if (now>=nextScan)
                {
                    nextScan=now+UnityEngine.Random.Range(.13f,.25f);
                    bool facing=Vector3.Dot(transform.forward,delta.normalized)>-.18f;
                    if (facing && CanSee(player))
                    {
                        if (IsPlayerAimingGunAt(player,transform.position))
                        {
                            ClearDailyActivity();
                            _isRoleAnchored=false;
                            reactionEnd=0;
                            SwitchToFlee(player.position);
                            return false;
                        }
                        float closing=Vector3.Dot(pc.MeasuredVelocity,-delta.normalized);
                        if (now>=nextReaction && OnPavement && dist<3.8f && (closing>3.45f || dist<.67f))
                            React(2,1.35f);
                        else if (now>=nextReaction && dist<15 && now>glanceUntil+2.2f &&
                            (pc.CurrentSpeed>3 || UnityEngine.Random.value<.19f))
                        {
                            glanceUntil=now+UnityEngine.Random.Range(.45f,1.1f);
                            lookPoint=player.position;
                        }
                    }
                }
                if (dist<8.4f && now>=nextReaction && pc.CurrentSpeed<3.3f && OnPavement && !HoldingWeapon(player))
                {
                    float dot=Vector3.Dot(player.forward,-delta.normalized);
                    float score=dot*4-dist;
                    if (dot>.52f && (greetFrame!=Time.frameCount || score>greetScore) && CanSee(player))
                    {
                        greetTarget=this;
                        greetScore=score;
                        greetFrame=Time.frameCount;
                    }
                }
                if (now<glanceUntil) lookPoint=player.position;
            }
            float wanted=now<glanceUntil ? Mathf.Clamp(Vector3.SignedAngle(transform.forward,
                Vector3.ProjectOnPlane(lookPoint-transform.position,Vector3.up),Vector3.up),-51,51) : 0;
            gaze=Mathf.Lerp(gaze,wanted,1-Mathf.Exp(-8*dt));
            if (now<reactionEnd)
            {
                bool friendly=reaction==1;
                float remain=reactionEnd-now;
                if (friendly) { smile=.76f; nod=remain>1 ? 6*Mathf.Sin((1.95f-remain)*6.6f) : 0; }
                else alert=.95f;
                if (_isRoleAnchored || !OnPavement) return false;
                _hasMoveIntent=false;
                if (dist<20 && delta.sqrMagnitude>.01f)
                    transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(delta),1-Mathf.Exp(-6*dt));
                if (!friendly && remain>.93f)
                {
                    Vector3 step=_kovoor ? KovoorStreet.Right*_side : -delta.normalized;
                    if ((!_kovoor || KovoorStreet.Side(transform.position)*_side<7.15f) &&
                        !Physics.Raycast(transform.position+Vector3.up*.8f,step,.8f,~0,QueryTriggerInteraction.Ignore))
                    {
                        _hasMoveIntent=true;
                        _desiredMoveDir=step;
                        _desiredMoveSpeed=1.05f;
                        _desiredTurnSpeed=0;
                    }
                }
                float wave=Mathf.SmoothStep(0,1,remain*3)*Mathf.SmoothStep(0,1,((friendly?1.95f:1.35f)-remain)*4);
                _hasCustomArmPose=true;
                _customArmUpperL=Quaternion.Euler(4-24*alert,0,-6);
                _customArmUpperR=Quaternion.Euler(5-wave*(friendly?65:46),0,6+wave*(17+Mathf.Sin(remain*10)*6));
                _customElbowL=-18-23*alert;
                _customElbowR=-17-wave*65;
                return true;
            }
            return false;
        }

        private static bool HoldingWeapon(Transform player) =>
            player.TryGetComponent<PlayerCombatController>(out var c) && c.ActiveSlot!=WeaponSlot.Fists;


        private void UpdateActivityPose(NpcDailyActivity act, float t)
        {
            _hasCustomArmPose = true;
            switch (act)
            {
                case NpcDailyActivity.TeaMasterPour:
                {
                    // Iconic Kerala "meter chaya" pull loop: cycles between high pouring & wiping counter!
                    float cycle = Mathf.Repeat(t, 7.5f);
                    if (cycle < 4.8f)
                    {
                        float pull = 0.5f + 0.5f * Mathf.Sin(t * 2.4f);
                        _customArmUpperR = Quaternion.Euler(Mathf.Lerp(-36f, -108f, pull), -12f, 10f);
                        _customElbowR = Mathf.Lerp(-82f, -38f, pull);
                        _customArmUpperL = Quaternion.Euler(Mathf.Lerp(-68f, -28f, pull), 14f, -10f);
                        _customElbowL = Mathf.Lerp(-74f, -88f, pull);
                    }
                    else
                    {
                        float wipe = Mathf.Sin(t * 5.2f);
                        _customArmUpperR = Quaternion.Euler(-48f, wipe * 28f, 10f);
                        _customElbowR = -52f;
                        _customArmUpperL = Quaternion.Euler(-28f, 10f, -8f);
                        _customElbowL = -64f;
                    }
                    break;
                }

                case NpcDailyActivity.DrinkTea:
                {
                    float cycle = Mathf.Repeat(t, 6.2f);
                    if (cycle < 2.2f)
                    {
                        // Sipping cup raised to mouth
                        float sip = Mathf.Sin(Mathf.Clamp01(cycle / 2.2f) * Mathf.PI);
                        _customArmUpperR = Quaternion.Euler(Mathf.Lerp(-34f, -72f, sip), -14f, 8f);
                        _customElbowR = Mathf.Lerp(-75f, -106f, sip);
                    }
                    else
                    {
                        // Holding cup relaxed & chatting
                        _customArmUpperR = Quaternion.Euler(-34f + Mathf.Sin(t * 1.6f) * 4f, -8f, 8f);
                        _customElbowR = -76f;
                    }
                    _customArmUpperL = Quaternion.Euler(-12f + Mathf.Sin(t * 1.2f) * 6f, 8f, -10f);
                    _customElbowL = -28f + Mathf.Sin(t * 1.7f) * 8f;
                    break;
                }

                case NpcDailyActivity.BakeryVendor:
                {
                    float wave = Mathf.Sin(t * 2.1f);
                    _customArmUpperR = Quaternion.Euler(-44f + wave * 12f, wave * 18f, 10f);
                    _customElbowR = -58f + wave * 10f;
                    _customArmUpperL = Quaternion.Euler(-26f - wave * 8f, 10f, -10f);
                    _customElbowL = -46f;
                    break;
                }

                case NpcDailyActivity.SweepStreet:
                {
                    float sweep = Mathf.Sin(t * 3.8f);
                    _customArmUpperR = Quaternion.Euler(-38f, sweep * 26f, 10f);
                    _customElbowR = -44f;
                    _customArmUpperL = Quaternion.Euler(-46f, sweep * 22f + 16f, -8f);
                    _customElbowL = -54f;
                    break;
                }

                case NpcDailyActivity.CheckPhone:
                {
                    float thumb = Mathf.Sin(t * 4.5f) * 3f;
                    _customArmUpperR = Quaternion.Euler(-44f + thumb * 0.4f, -18f, 8f);
                    _customElbowR = -92f + thumb;
                    _customArmUpperL = Quaternion.Euler(-20f, 12f, -6f);
                    _customElbowL = -56f;
                    break;
                }

                case NpcDailyActivity.Chat:
                {
                    if (partner) { Converse(); break; }
                    float talk = Mathf.Sin(t * 3.2f);
                    float talk2 = Mathf.Cos(t * 2.3f);
                    _customArmUpperR = Quaternion.Euler(-26f - Mathf.Max(0f, talk) * 28f, -14f + talk2 * 10f, 10f);
                    _customElbowR = -46f - Mathf.Abs(talk) * 30f;
                    _customArmUpperL = Quaternion.Euler(-22f - Mathf.Max(0f, -talk) * 22f, 12f - talk2 * 8f, -10f);
                    _customElbowL = -38f - Mathf.Abs(talk2) * 24f;
                    break;
                }

                case NpcDailyActivity.BrowseShop:
                {
                    float think = Mathf.Sin(t * 1.1f);
                    _customArmUpperR = Quaternion.Euler(-52f + think * 6f, -16f, 6f);
                    _customElbowR = -98f;
                    _customArmUpperL = Quaternion.Euler(-16f, 10f, -12f);
                    _customElbowL = -36f;
                    break;
                }

                case NpcDailyActivity.WaitLookAround:
                case NpcDailyActivity.BeachRelax:
                default:
                {
                    float sway = Mathf.Sin(t * 0.9f);
                    _customArmUpperR = Quaternion.Euler(-12f + sway * 5f, -6f, 10f);
                    _customElbowR = -32f;
                    _customArmUpperL = Quaternion.Euler(-12f - sway * 5f, 6f, -10f);
                    _customElbowL = -32f;
                    break;
                }
            }
        }

        private void SpawnPropForActivity(NpcDailyActivity act)
        {
            EnsurePropMaterials();
            Transform rightHand = FindHandBone(isRight: true);
            Transform leftHand = FindHandBone(isRight: false);

            switch (act)
            {
                case NpcDailyActivity.TeaMasterPour:
                    _activeProp = MakeHandProp("TeaKettleCup", PrimitiveType.Cylinder, rightHand, new Vector3(0f, -0.05f, 0.04f), new Vector3(0.085f, 0.06f, 0.085f), _propSteelMat);
                    _activePropSecondary = MakeHandProp("TeaGlass", PrimitiveType.Cylinder, leftHand, new Vector3(0f, -0.05f, 0.04f), new Vector3(0.065f, 0.055f, 0.065f), _propTeaMat);
                    break;

                case NpcDailyActivity.DrinkTea:
                    _activeProp = MakeHandProp("TeaCup", PrimitiveType.Cylinder, rightHand, new Vector3(0f, -0.05f, 0.04f), new Vector3(0.065f, 0.055f, 0.065f), _propTeaMat);
                    break;

                case NpcDailyActivity.CheckPhone:
                    _activeProp = MakeHandProp("PhoneProp", PrimitiveType.Cube, rightHand, new Vector3(0f, -0.05f, 0.05f), new Vector3(0.07f, 0.015f, 0.13f), _propPhoneMat);
                    break;

                case NpcDailyActivity.SweepStreet:
                    _activeProp = MakeHandProp("BroomHandle", PrimitiveType.Cylinder, rightHand, new Vector3(0f, -0.34f, 0.20f), new Vector3(0.025f, 0.56f, 0.025f), _propBroomMat);
                    if (_activeProp != null) _activeProp.transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
                    break;
            }
        }

        private Transform FindHandBone(bool isRight)
        {
            KeralaResident res = GetComponentInChildren<KeralaResident>();
            if (res != null && res.elbows != null && res.elbows.Length >= 2)
            {
                Transform el = res.elbows[isRight ? 1 : 0];
                if (el != null) return el;
            }
            return isRight ? rightArmPivot : leftArmPivot;
        }

        private static GameObject MakeHandProp(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            if (parent == null) return null;
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        private static void EnsurePropMaterials()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (_propSteelMat == null) _propSteelMat = MakePropMat(s, "Mat_Prop_Steel", new Color(0.82f, 0.84f, 0.86f), 0.85f, 0.22f);
            if (_propTeaMat == null) _propTeaMat = MakePropMat(s, "Mat_Prop_Chaya", new Color(0.76f, 0.45f, 0.20f), 0.05f, 0.35f);
            if (_propPhoneMat == null) _propPhoneMat = MakePropMat(s, "Mat_Prop_Phone", new Color(0.10f, 0.12f, 0.16f), 0.45f, 0.18f);
            if (_propBroomMat == null) _propBroomMat = MakePropMat(s, "Mat_Prop_Broom", new Color(0.56f, 0.42f, 0.22f), 0.0f, 0.82f);
        }

        private static Material MakePropMat(Shader s, string name, Color col, float metallic, float roughness)
        {
            Material m = new Material(s) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 1f - roughness);
            return m;
        }
    }
}
