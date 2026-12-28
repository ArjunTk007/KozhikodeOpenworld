using UnityEngine;
using KozhikodeOpenWorld.World;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.NPC;

namespace KozhikodeOpenWorld.World
{
    // Distances along the rebuilt street, in metres from the Kovoor survey origin.
    internal static class KovoorStreet
    {
        internal static readonly Vector3 Forward = new Vector3(.9784f, 0, .2069f).normalized;
        internal static readonly Vector3 Right = Vector3.Cross(Vector3.up, Forward);
        static readonly Vector3 Start = new Vector3(7263.27f, 0, 5210.85f);
        static readonly Color32[] Shirts = {
            new Color32(218,217,197,255), new Color32(80,135,157,255), new Color32(144,72,57,255),
            new Color32(73,101,83,255), new Color32(202,154,72,255), new Color32(66,74,97,255)
        };
        internal static void Tint(Renderer part,Color color)
        {
            if(!part)return;
            var props=new MaterialPropertyBlock();
            part.GetPropertyBlock(props);
            props.SetColor("_BaseColor",color);
            props.SetColor("_Color",color);
            part.SetPropertyBlock(props);
        }
        internal static void Dress(Transform person,int variant)
        {
            var resident=person.GetComponentInChildren<KeralaResident>();
            if(resident){resident.Style(variant);return;}
            var shirt=person.Find("Torso");
            if(shirt)Tint(shirt.GetComponent<Renderer>(),Shirts[variant%Shirts.Length]);
        }
        static readonly RaycastHit[] Ground = new RaycastHit[24];
        internal static readonly float[] Crossings = {131,185,389};
        internal static float Along(Vector3 p) => 90 + Vector3.Dot(p - Start, Forward);
        internal static float Side(Vector3 p) => Vector3.Dot(p - Start, Right);
        internal static bool OnStrip(Vector3 p) => p.y > -5 && Along(p) >= 90 && Along(p) <= 490 && Mathf.Abs(Side(p)) < 32;
        internal static bool Near(Vector3 p) => OnStrip(p) && p.y < 45;
        internal static Vector3 Point(float t, float side) => Start + Forward * (t - 90) + Right * side;
        internal static bool Surface(float t,float side,out Vector3 p)
        {
            p = Point(t,side);
            if (!WorldChunkStreamer.IsWorldPosLoaded(p)) return false;
            int count = Physics.RaycastNonAlloc(p + Vector3.up*28, Vector3.down, Ground, 27, ~0, QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var h=Ground[i];
                if(h.collider.name != "Road_C04_Asphalt" && h.collider.name != "Paving") continue;
                p.y = Mathf.Max(p.y,h.point.y);
            }
            return p.y>0;
        }
        internal static bool Visible(Vector3 p)
        {
            var camera=Camera.main;
            if(!camera) return false;
            var v=camera.WorldToViewportPoint(p+Vector3.up);
            return v.z>0 && v.x>-.08f && v.x<1.08f && v.y>-.12f && v.y<1.12f;
        }
    }
}

namespace KozhikodeOpenWorld.Managers
{
    public partial class PedestrianManager
    {
        internal GameObject RiderSource => pedestrianPrefabs.Find(p => p && p.name.EndsWith("_Casual")) ?? (pedestrianPrefabs.Count>0 ? pedestrianPrefabs[0] : null);
        int _localSerial;
        void PopulateKovoor()
        {
            _spawnTimer += Time.deltaTime;
            if (_spawnTimer < .19f) return;
            if (_activeNpcs.Count >= 28) return;
            _spawnTimer=0;
            for(int n=0;n<16;n++)
            {
                float centre = KovoorStreet.Along(playerTransform.position);
                float t = Random.Range(Mathf.Max(94,centre-103),Mathf.Min(486,centre+103));
                int side = Random.value<.5f ? 1:-1;
                int dir = Random.value<.5f ? 1:-1;
                bool stop = n<5 && _localSerial%9==0 && Mathf.Abs(centre-111)<96;
                if(stop) { t=Random.Range(115f,122f);side=-1;dir=-1; }
                if(Mathf.Abs(t-158)<15 || (side>0 && Mathf.Abs(t-425)<12)) continue;
                if(!KovoorStreet.Surface(t,side*6.55f,out var p)) continue;
                float range=Vector3.Distance(p,playerTransform.position);
                if(range<17 || (range<52 && KovoorStreet.Visible(p))) continue;
                if(Physics.CheckCapsule(p+Vector3.up*.52f,p+Vector3.up*1.46f,.41f,~0,QueryTriggerInteraction.Ignore))continue;
                var source=pedestrianPrefabs[Random.Range(0,pedestrianPrefabs.Count)];
                if(!source)continue;
                var npc=Instantiate(source,p,Quaternion.LookRotation(KovoorStreet.Forward*dir),_npcContainer).GetComponent<PedestrianNPC>();
                npc.Initialize(walkNetwork,0,0,dir,Random.Range(1.16f,1.78f),0);
                KovoorStreet.Dress(npc.transform,_localSerial);
                npc.StartKovoor(side,stop,_localSerial++%3==1);
                npc.OnNeedsRecycle+=HandleRecycle;
                _activeNpcs.Add(npc);
                return;
            }
        }
    }

    public partial class TrafficManager
    {
        GameObject _localBike;
        int _sequence;
        void PopulateKovoor()
        {
            _spawnTimer+=Time.deltaTime;
            if(_spawnTimer<.32f || _activeTraffic.Count>=17)return;
            _spawnTimer=0;
            if(!_localBike)_localBike=Resources.Load<GameObject>("Suzuki_MAX_100");
            var pedestrians=GetComponent<PedestrianManager>();
            bool bike=_sequence%4==1 && _localBike && pedestrians && pedestrians.RiderSource;
            bool bus=_sequence%12==0;
            bool auto=!bus && !bike && _sequence%3!=2;
            var source=bike?_localBike:vehiclePrefabs.Find(o=>o && o.name.Contains(bus?"KSRTC":auto?"Auto":"Sedan"));
            if(!source)source=vehiclePrefabs[0];
            if(!source)return;
            float centre=KovoorStreet.Along(playerTransform.position);
            for(int n=0;n<18;n++)
            {
                int dir=Random.value<.5f ? 1:-1;
                float t=Random.Range(Mathf.Max(95,centre-205),Mathf.Min(485,centre+205));
                if(n<5 && _sequence>14)t=dir>0?Random.Range(95f,110f):Random.Range(463f,484f);
                if(bus && centre>155 && centre<306 && n<8){dir=1;t=96;}
                if(t<120)dir=1;
                if(t>457)dir=-1;
                if(Mathf.Abs(t-centre)<36 || Mathf.Abs(t-centre)>210 || Mathf.Abs(t-158)<14 || Mathf.Abs(t-425)<13)continue;
                if(Mathf.Abs(t-131)<8||Mathf.Abs(t-185)<8||Mathf.Abs(t-389)<8)continue;
                float lane=bus?2.75f:bike?3.54f:auto?Random.Range(2.55f,3.05f):2.38f;
                if(!KovoorStreet.Surface(t,-dir*lane,out var p))continue;
                if(Mathf.Abs(t-centre)<104 && KovoorStreet.Visible(p))continue;
                var rot=Quaternion.LookRotation(dir*KovoorStreet.Forward);
                if(Physics.CheckBox(p+Vector3.up*1.39f,new Vector3(1.48f,1.06f,bus?10:7),rot,~0,QueryTriggerInteraction.Ignore))continue;
                var go=Instantiate(source,p+Vector3.up*.11f,rot,_trafficContainer);
                var ai=go.GetComponent<TrafficVehicleAI>() ?? go.AddComponent<TrafficVehicleAI>();
                float speed=bus?Random.Range(42f,49f):auto?Random.Range(22f,30f):Random.Range(28f,37f);
                ai.Initialize(roadNetwork,0,0,dir,speed);
                ai.StartKovoor(lane,bus,(bike||auto)&&pedestrians?pedestrians.RiderSource:null,playerTransform,_sequence);
                ai.OnNeedsRecycle+=HandleVehicleRecycle;
                _activeTraffic.Add(ai);
                _sequence++;
                return;
            }
        }
    }
}

namespace KozhikodeOpenWorld.NPC
{
    public partial class PedestrianNPC
    {
        bool _kovoor, _toShelter, _crossing;
        internal bool IsKovoorTrip => _kovoor;
        int _side;
        float _zebra, _pauseUntil, _browseAt, _waitAt, _idleTime;
        readonly Collider[] _streetUsers = new Collider[32];
        internal bool RequestsCrossing => _kovoor && !_knockedDown && _panicTimer<=0 &&
            (_crossing || (_waitAt>0 && Time.time-_waitAt>.6f));
        internal void StartKovoor(int side,bool shelter,bool cross)
        {
            _kovoor=true;
            _side=side;
            _toShelter=shelter;
            _browseAt=KovoorStreet.Along(transform.position)+_direction*Random.Range(5f,26f);
            if(cross && !shelter)
            {
                float best=48;
                foreach(float z in KovoorStreet.Crossings)
                {
                    float dist=Mathf.Abs(z-KovoorStreet.Along(transform.position));
                    if(dist<best){best=dist;_zebra=z;}
                }
                if(_zebra>0)_direction=_zebra>KovoorStreet.Along(transform.position)?1:-1;
            }
        }

        bool GapClear()
        {
            Vector3 centre=KovoorStreet.Point(_zebra,0);
            centre.y=transform.position.y+1;
            int count=Physics.OverlapBoxNonAlloc(centre,new Vector3(5.25f,2,30),_streetUsers,
                Quaternion.LookRotation(KovoorStreet.Forward),~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var body=_streetUsers[i].attachedRigidbody;
                if(!body || !body.TryGetComponent<KeralaVehicleController>(out _))continue;
                float dz=_zebra-KovoorStreet.Along(body.position);
                float speed=Vector3.Dot(body.linearVelocity,KovoorStreet.Forward);
                float margin=body.TryGetComponent<BoxCollider>(out var box)?box.size.z*.5f:2;
                if(Mathf.Abs(dz)<margin+1.1f || (dz*speed>0 && Mathf.Abs(speed)>.55f &&
                   Mathf.Abs(dz)-margin<Mathf.Abs(speed)*3.2f)) return false;
            }
            return count<_streetUsers.Length;
        }

        void WalkKovoor()
        {
            Vector3 pos=transform.position;
            float t=KovoorStreet.Along(pos), side=KovoorStreet.Side(pos);
            _hasMoveIntent=false;
            if(Time.time<_pauseUntil)return;
            if(Mathf.Abs(side)>14 || t<90 || t>490){Recycle();return;}
            if(!_crossing && ((t<94 && _direction<0) || (t>486 && _direction>0)))
            {
                if(!KovoorStreet.Visible(pos)){Recycle();return;}
                _direction*=-1;
            }
            if(_toShelter && t<=112.6f)
            {
                _toShelter=false;
                _pauseUntil=Time.time+Random.Range(6,14);
                ResetLimbPoses();
                return;
            }
            if(!_crossing && _zebra>0 && (_zebra-t)*_direction<.32f)
            {
                if(_waitAt==0){_waitAt=Time.time;ResetLimbPoses();}
                if(Time.time-_waitAt>14)
                {
                    // Give up if a parked vehicle is obstructing the crossing.
                    _zebra=_waitAt=0;
                    _direction=-_direction;
                    return;
                }
                if(Time.time-_waitAt<1 || !GapClear())return;
                _crossing=true;
            }
            if(_crossing && side*_side < -6.04f)
            {
                _side=-_side;
                _crossing=false;
                _zebra=_waitAt=0;
            }
            if(!_crossing && !_toShelter && _zebra==0 && _browseAt>0 && (t-_browseAt)*_direction>0)
            {
                _browseAt=0;
                if(Random.value<.48f){_pauseUntil=Time.time+Random.Range(1.1f,4f);ResetLimbPoses();return;}
            }
            if(!_crossing && (Mathf.Abs(t-158)<12 || (_side>0 && Mathf.Abs(t-425)<10)))
                _direction=t<250?(t<158?-1:1):(t<425?-1:1);
            float lane=_side*6.55f+_direction*.34f;
            if(_side<0 && Mathf.Abs(t-111)<4.5f)lane=-6.14f;
            Vector3 goal=_crossing?KovoorStreet.Point(_zebra+_side*.41f,-_side*6.55f):
                KovoorStreet.Point(t+_direction*1.18f,lane);
            Vector3 move=goal-pos;move.y=0;
            float pace=_crossing?1.94f:walkSpeed;
            if(!_crossing)
            {
                int count=Physics.OverlapSphereNonAlloc(pos+Vector3.up+move.normalized*.72f,.54f,_streetUsers,~0,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                {
                    var hit=_streetUsers[i];
                    if(hit.attachedRigidbody==_rb)continue;
                    if(hit.TryGetComponent<PedestrianNPC>(out var other) && other._direction==_direction && other._hasMoveIntent)
                        pace=Mathf.Min(pace,other.walkSpeed*.9f);
                    else if(hit is CharacterController || hit.attachedRigidbody || hit.name=="Lamp post")
                        move+=KovoorStreet.Right*(side>_side*6.55f?-.85f:.85f);
                }
                _idleTime=_rb.linearVelocity.sqrMagnitude<.035f?_idleTime+Time.deltaTime:0;
                if(_idleTime>2.2f){_direction*=-1;_idleTime=0;_toShelter=false;_zebra=_waitAt=0;}
            }
            _hasMoveIntent=true;
            _desiredMoveDir=move.normalized;
            _desiredMoveSpeed=pace;
            _desiredTurnSpeed=turnSpeed;
            AnimateWalkLimbs(Time.deltaTime*pace/walkSpeed);
        }
    }
}

namespace KozhikodeOpenWorld.Vehicles
{
    public partial class TrafficVehicleAI
    {
        bool _kovoor, _bus, _served;
        internal bool IsKovoorTrip => _kovoor;
        float _lane, _nose, _depart, _steering;
        GameObject _rider;
        Transform _observer;
        readonly Collider[] _nearby=new Collider[64];
        internal void StartKovoor(float lane,bool bus,GameObject rider,Transform observer,int serial)
        {
            _kovoor=true;
            _observer=observer;
            _lane=lane;
            _bus=bus;
            _nose=TryGetComponent<BoxCollider>(out var box)?box.size.z/2:2;
            _served=!bus || _direction<0 || KovoorStreet.Along(transform.position)>108;
            if(!rider)
            {
                if(!_bus)
                {
                    // Only tint the main body paint shared by the hood and body panels.
                    var parts=GetComponentsInChildren<MeshRenderer>(true);
                    Material paint=null;
                    foreach(var part in parts)if(part.name=="hood_part.001"){paint=part.sharedMaterial;break;}
                    if(paint && serial%5!=0)
                    {
                        Color32 color=serial%3==0?new Color32(214,212,200,255):
                            serial%3==1?new Color32(48,70,88,255):new Color32(135,139,141,255);
                        foreach(var part in parts)if(part.sharedMaterial==paint)KovoorStreet.Tint(part,color);
                    }
                }
                return;
            }
            bool bike=_vehicle.IsMotorcycle;
            if(bike && !_vehicle.RiderSeatAnchor)return;
            // Copy visible parts only. A seated rider must not run walking physics.
            _rider=new GameObject("Commuter");
            _rider.transform.SetParent(bike?_vehicle.RiderSeatAnchor:transform,false);
            _rider.transform.localPosition=bike?Vector3.down*.21f:new Vector3(0,-.03f,.32f);
            if(!bike)_rider.transform.localScale=Vector3.one*.86f;
            foreach(Transform part in rider.transform)
            {
                var copy=Instantiate(part,_rider.transform,false);
                int side=part.name.StartsWith("Left")?-1:1;
                copy.name=part.name;
                if(part.name.Contains("LegPivot"))
                {
                    copy.localRotation=Quaternion.Euler(bike?-30:-46,0,side*12);
                    if(!bike)copy.localScale*=.71f;
                }
                if(part.name.Contains("ArmPivot"))copy.localRotation=Quaternion.Euler(-64,0,side*4);
            }
            KovoorStreet.Dress(_rider.transform,serial);
            _rider.GetComponentInChildren<KeralaResident>()?.Seat(bike);
        }

        enum BusMove { Follow, Pass, Merge }
        BusMove _move;
        Rigidbody _passing;
        Collider[] _passScan;
        float _retryAt, _passSide, _started, _hornAt;

        // Use road coordinates in the bus's travel direction, independent of steering and roll.
        float BusLine(Vector3 pos, Vector3 forward, float t, float side, float speed, float home)
        {
            if (!_served || Time.time < _retryAt) return home;
            float room = _direction > 0 ? 381-t : t-193;
            if (_move == BusMove.Follow && (t<193 || t>381 || room<42 || speed<2)) return home;
            if (_move == BusMove.Merge && Mathf.Abs(side-home)<.36f)
            {
                _move=BusMove.Follow;
                _retryAt=Time.time+.55f;
                return home;
            }

            _passScan ??= new Collider[128];
            int n=Physics.OverlapBoxNonAlloc(pos+forward*71+Vector3.up*1.45f,
                new Vector3(5.1f,2.5f,85),_passScan,Quaternion.LookRotation(forward),~0,QueryTriggerInteraction.Ignore);
            float first=31;
            Rigidbody candidate=null;
            bool mergeClear=n<_passScan.Length;
            for(int i=0;i<n;i++)
            {
                var col=_passScan[i];
                var rb=col.attachedRigidbody;
                if(!rb || col is WheelCollider || col.transform.IsChildOf(transform)) continue;
                float d=Vector3.Dot(rb.position-pos,forward);
                float x=KovoorStreet.Side(rb.position)*_direction;
                float half=col is BoxCollider box ? box.size.z*.5f : .6f;
                if(x<-.6f && Mathf.Abs(d)<_nose+half+3.1f) mergeClear=false;
                if(d<=_nose+half+1.35f || d>=first || x> -1.35f || half>3 ||
                   !rb.TryGetComponent<KeralaVehicleController>(out _) || Vector3.Dot(rb.transform.forward,forward)<.8f)continue;
                candidate=rb;
                first=d;
            }
            if(_move==BusMove.Merge) return home;
            bool starting=_move==BusMove.Follow;
            var lead=starting?candidate:_passing;
            if(!lead)
            {
                if(!starting && mergeClear)_move=BusMove.Merge;
                return starting || mergeClear?home:_passSide;
            }
            float ahead=Vector3.Dot(lead.position-pos,forward);
            float pace=Vector3.Dot(lead.linearVelocity,forward);
            float width=lead.TryGetComponent<BoxCollider>(out var hull)?hull.size.x*.5f:1f;
            float passSide=Mathf.Clamp(KovoorStreet.Side(lead.position)*_direction+width+1.99f,.22f,1.55f);
            float top=cruiseSpeedKmh/3.6f;
            float duration=Mathf.Max(0,ahead+9)/Mathf.Max(1,top-pace)+2.2f+Mathf.Clamp01((7-speed)/4)*2;
            float need=duration*top;
            bool blocked=n>=_passScan.Length || room<need || pace<-.5f || top-pace<2;
            if(starting && (blocked || ahead>Mathf.Min(29,13+speed*1.6f)))return home;
            for(int i=0;i<n && !blocked;i++)
            {
                var col=_passScan[i];
                if(col is TerrainCollider || col is WheelCollider || col.transform.IsChildOf(transform))continue;
                var body=col.attachedRigidbody;
                if(body==lead)continue;
                var point=col.bounds.center;
                if(!body && !(col is CharacterController))
                {
                    if(col is MeshCollider)continue;
                    point=col.ClosestPoint(pos+forward*Mathf.Clamp(Vector3.Dot(point-pos,forward),0,need)+Vector3.up);
                }
                float d=Vector3.Dot(point-pos,forward);
                float x=KovoorStreet.Side(point)*_direction;
                if(d< -8 || Mathf.Abs(x)>5)continue;
                float v=body?Vector3.Dot(body.linearVelocity,forward):0;
                float extent=col is BoxCollider b?b.size.x*.5f:.45f;
                if(x+extent>passSide-1.7f && x-extent<passSide+1.7f &&
                   d<need+Mathf.Max(0,-v)*duration+7)blocked=true;
                if(x<-.75f && d>ahead && d<need-v*duration+6)blocked=true;
            }
            if(starting)
            {
                if(blocked)return home;
                _started=Time.time;
                _passing=lead;
                _move=BusMove.Pass;
                _passSide=passSide*_direction;
                if(Time.time>=_hornAt && TryGetComponent<KeralaVehiclePolish>(out var sound))
                {
                    sound.SignalPass();
                    _hornAt=Time.time+7;
                }
            }
            else if(mergeClear && (ahead< -9 || blocked || Time.time-_started>10))
            {
                _move=BusMove.Merge;
                _passing=null;
                return home;
            }
            return _passSide;
        }

        void DriveKovoor()
        {
            Vector3 pos=transform.position;
            float t=KovoorStreet.Along(pos);
            float side=KovoorStreet.Side(pos);
            // Finish departing trips past the visible edge, without seeding traffic outside the pilot.
            if(t<90 || t>490)
            {
                if(t<53 || t>545 || !_observer || (pos-_observer.position).sqrMagnitude>6400 || !KovoorStreet.Visible(pos))
                {Recycle();return;}
            }
            if(pos.y<0 || Mathf.Abs(side)>9 || !WorldChunkStreamer.IsWorldPosLoaded(pos)){Recycle();return;}
            Vector3 forward=KovoorStreet.Forward*_direction;
            float speed=_vehicle.SpeedKmh/3.6f;
            float limit=cruiseSpeedKmh/3.6f;
            if(Time.timeScale==0)return;
            float desiredSide=-_direction*_lane;
            if(_bus && _direction==1)
                desiredSide-=.92f*Mathf.SmoothStep(0,1,1-Mathf.Abs(t-111)/17);
            if(t<90)desiredSide+=.003f*(90-t)*(90-t);
            if(_bus)desiredSide=BusLine(pos,forward,t,side,speed,desiredSide);
            float look=(_bus?7:5)+speed*.42f;
            Vector3 aim=forward*look+KovoorStreet.Right*(desiredSide-side);
            float angle=Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward,Vector3.up),aim,Vector3.up);
            _steering=Mathf.MoveTowards(_steering,Mathf.Clamp(angle/(_bus?25f:34f),-1,1),Time.deltaTime*2.9f);
            if(Mathf.Abs(t-158)<20 || Mathf.Abs(t-425)<19)limit=Mathf.Min(limit,5.7f);
            if(_bus)
            {
                foreach(float crossing in KovoorStreet.Crossings)
                {
                    float toCrossing=(crossing-t)*_direction;
                    if(toCrossing>-5 && toCrossing<32)
                        limit=Mathf.Min(limit,6.4f+Mathf.Max(0,toCrossing-9)*.27f);
                }
            }
            float gap=100, lead=0;
            if(!_served)
            {
                float remaining=111-t;
                if(remaining<.96f && speed<.45f && _depart==0)_depart=Time.time+5;
                if(_depart>0 && Time.time>_depart)_served=true;
                else limit=Mathf.Min(limit,Mathf.Sqrt(Mathf.Max(0,remaining-.5f)*4.3f));
            }
            float range=Mathf.Max(22,speed*3.3f);
            int count=Physics.OverlapBoxNonAlloc(pos+Vector3.up*1.25f+forward*(range*.5f),
                new Vector3(10,1.13f,range*.5f),_nearby,Quaternion.LookRotation(forward),~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var col=_nearby[i];
                if(col.transform.IsChildOf(transform) || col is WheelCollider || col is TerrainCollider || col is MeshCollider)continue;
                var body=col.attachedRigidbody;
                var centre=col.bounds.center;
                float ahead=Vector3.Dot(centre-pos,forward);
                if(ahead<=0)continue;
                float lateral=KovoorStreet.Side(centre);
                if(!body && !(col is CharacterController))
                {
                    // World boxes can be rotated across the road. Measure the actual closest surface.
                    Vector3 probe=pos+Vector3.up+forward*Mathf.Clamp(ahead,0,range);
                    Vector3 point=col.ClosestPoint(probe);
                    if(Mathf.Abs(KovoorStreet.Side(point)-side)>(_bus?1.43f:1.09f))continue;
                    float wall=Vector3.Dot(col.ClosestPoint(pos+Vector3.up)-pos,forward)-_nose-1;
                    if(wall<gap){gap=wall;lead=0;}
                    continue;
                }
                float otherSpeed=body?Vector3.Dot(body.linearVelocity,forward):0;
                bool person=col.TryGetComponent<PedestrianNPC>(out var ped);
                if(person && ped.RequestsCrossing && ahead>_nose+1)
                {
                    if(ahead-_nose-2.6f<gap){gap=ahead-_nose-2.6f;lead=0;}
                    continue;
                }
                float halfWidth=col is BoxCollider box?box.size.x*.5f:.33f;
                float margin=(_bus?1.43f:_vehicle.IsMotorcycle?.57f:1.09f)+halfWidth;
                float across=body?Vector3.Dot(body.linearVelocity,KovoorStreet.Right):0;
                float predicted=lateral+across*Mathf.Clamp(ahead/Mathf.Max(3,speed),0,1.75f);
                if(Mathf.Min(Mathf.Abs(lateral-side),Mathf.Abs(predicted-desiredSide))>margin)continue;
                float length=col is BoxCollider hull?hull.size.z*.5f:.35f;
                float separation=ahead-_nose-length-1.45f;
                if(_bus && _move==BusMove.Pass && body && body==_passing)
                {
                    // A bus still needs space to swing out before drawing alongside.
                    if(Mathf.Abs(lateral-side)>margin+.12f)continue;
                    if(separation>6f)separation+=3f;
                }
                if(separation<gap){gap=separation;lead=Mathf.Max(0,otherSpeed);}
            }
            float safe=Mathf.Sqrt(Mathf.Max(0,lead*lead+5.2f*gap));
            limit=Mathf.Min(Mathf.Min(limit,safe),Mathf.Max(0,lead*.65f+gap/(_bus?1.02f:1.42f)));
            bool stop=limit<.45f || speed>limit+.65f;
            float throttle=stop?0:Mathf.Clamp((limit-speed)*.38f+.13f,0,_bus?.86f:_vehicle.IsMotorcycle?.32f:.57f);
            _vehicle.SetAIInput(true,throttle,_steering,stop,cruiseSpeedKmh);
            _stuckTimer=speed<.35f && limit>2?_stuckTimer+Time.deltaTime:0;
            if(_stuckTimer>9 && !KovoorStreet.Visible(pos))Recycle();
        }
    }
}




