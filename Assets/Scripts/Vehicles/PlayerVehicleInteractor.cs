using System.Collections;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Vehicles
{
    /// <summary>
    /// Handles GTA-style entering and exiting of nearby KeralaVehicleController vehicles using the F key.
    /// </summary>
    public class PlayerVehicleInteractor : MonoBehaviour
    {
        [SerializeField] private float interactRadius = 3.8f;
        [SerializeField, Min(0f)] private float reenterCooldownAfterEject = 0.85f;
        [SerializeField] private ThirdPersonPlayerController playerController;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private Transform playerCameraTarget;

        private CharacterController _characterController;
        private Renderer[] _playerRenderers;
        private KeralaVehicleController _nearbyVehicle;
        private KeralaVehicleController _currentVehicle;
        private float _reenterLockUntil;

        public KeralaVehicleController NearbyVehicle => _nearbyVehicle;
        public KeralaVehicleController CurrentVehicle => _currentVehicle;

        private void Awake()
        {
            _characterController = GetComponent<CharacterController>();
            _playerRenderers = GetComponentsInChildren<Renderer>(true);

            if (playerController == null)
            {
                playerController = GetComponent<ThirdPersonPlayerController>();
            }

            if (cameraController == null && Camera.main != null)
            {
                cameraController = Camera.main.GetComponent<ThirdPersonCameraController>();
            }

            if (playerCameraTarget == null)
            {
                Transform found = transform.Find("CameraTarget");
                playerCameraTarget = found != null ? found : transform;
            }
        }

        private void Update()
        {
            if (Time.timeScale <= 0.0001f) return;
            if (_currentVehicle == null && !ReferenceEquals(_currentVehicle,null))
            {
                Release(transform.position);
                return;
            }
            if (ChangingSeat)
            {
                AdvanceSeat(Time.deltaTime);
                return;
            }

            if (_currentVehicle == null)
            {
                _nearbyVehicle = FindNearestVehicle();
            }
            else
            {
                if (_currentVehicle.IsDestroyed)
                {
                    ExitVehicle();
                    return;
                }

                if (_currentVehicle.IsMotorcycle && _currentVehicle.RiderSeatAnchor != null)
                {
                    transform.SetPositionAndRotation(_currentVehicle.RiderSeatAnchor.position, _currentVehicle.RiderSeatAnchor.rotation);
                }
                else
                {
                    transform.position = _currentVehicle.transform.position;
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame)
            {
                if (_currentVehicle != null)
                {
                    BeginExit();
                }
                else if (_nearbyVehicle != null && Time.time >= _reenterLockUntil)
                {
                    EnterVehicle(_nearbyVehicle);
                }
            }
        }

        private KeralaVehicleController FindNearestVehicle()
        {
            KeralaVehicleController[] allVehicles = FindObjectsByType<KeralaVehicleController>(FindObjectsSortMode.None);
            KeralaVehicleController best = null;
            float bestDistSq = interactRadius * interactRadius;
            Vector3 pos = transform.position;

            foreach (KeralaVehicleController v in allVehicles)
            {
                if (v == null || v.IsDriven || v.IsDestroyed || v.SpeedKmh > 5f) continue;
                float dSq = (v.transform.position - pos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = v;
                }
            }

            return best;
        }

        private enum Phase { Idle, Approach, Enter, Brake, Exit }
        private Phase _phase;
        private float _clock, _width, _length, _doorZ;
        private Vector3 _stand, _waypoint;
        private bool _around;
        public bool BrakingForExit => _phase == Phase.Brake;
        public bool ChangingSeat => _phase != Phase.Idle;
        public bool Posing => _phase == Phase.Enter || _phase == Phase.Exit;
        public float SeatTime { get; private set; }
        public float ApproachSpeed { get; private set; }
        public float Side { get; private set; }
        public Vector3 DoorHand { get; private set; }
        public Vector3 StandPoint => _currentVehicle.transform.TransformPoint(_stand);
        public Vector3 SeatHip { get; private set; }
        private readonly System.Collections.Generic.List<(Transform part, Vector3 pos, Quaternion rot)> _door = new();
        private Vector3 _hinge, _handle;
        private static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

        private bool ChooseSide(KeralaVehicleController v)
        {
            Transform tr = v.transform;
            var box = v.GetComponent<BoxCollider>();
            _width = v.IsMotorcycle ? .26f : box ? Mathf.Clamp(box.size.x*.5f,.62f,1.3f) : .9f;
            _length = box ? box.size.z*.5f : 2.1f;
            float preferred = v.IsMotorcycle ? (tr.InverseTransformPoint(transform.position).x > .06f ? 1 : -1) : 1;
            if (_currentVehicle && v.IsMotorcycle) preferred = -1;
            for (int i=0;i<2;i++)
            {
                Side = i==0 ? preferred : -preferred;
                _doorZ = v.IsMotorcycle && v.RiderSeatAnchor ? tr.InverseTransformPoint(v.RiderSeatAnchor.position).z : .15f;
                _door.Clear();
                if (!v.IsMotorcycle) FindDoor(tr);
                Vector3 pad = tr.TransformPoint(Side*(_width+.50f),0,_doorZ-(v.IsMotorcycle ? .04f : .46f));
                float y = float.NegativeInfinity;
                foreach (var hit in Physics.RaycastAll(pad+Vector3.up*1.1f,Vector3.down,2.4f,~0,QueryTriggerInteraction.Ignore))
                    if (!hit.transform.IsChildOf(tr) && !hit.transform.IsChildOf(transform) && hit.normal.y>.68f)
                        y = Mathf.Max(y,hit.point.y);
                if (float.IsNegativeInfinity(y)) continue;
                pad.y=y+.035f;
                bool clear=true;
                foreach (var col in Physics.OverlapCapsule(pad+Vector3.up*.39f,pad+Vector3.up*1.47f,.36f,~0,QueryTriggerInteraction.Ignore))
                    if (!col.transform.IsChildOf(tr) && !col.transform.IsChildOf(transform)) clear=false;
                if (!v.IsMotorcycle && _door.Count>0)
                {
                    // Leave room for the outer edge of the door throughout its swing.
                    Vector3 edge=tr.TransformPoint(_hinge+Quaternion.Euler(0,-Side*65,0)*(_handle-_hinge));
                    foreach (var col in Physics.OverlapCapsule(edge-tr.up*.30f,edge+tr.up*.32f,.14f,~0,QueryTriggerInteraction.Ignore))
                        if (!col.transform.IsChildOf(tr) && !col.transform.IsChildOf(transform)) clear=false;
                }
                if (!clear) continue;
                _stand=tr.InverseTransformPoint(pad);
                return true;
            }
            _door.Clear();
            return false;
        }

        private void EnterVehicle(KeralaVehicleController vehicle)
        {
            if (!vehicle || vehicle.IsDestroyed || vehicle.IsDriven || vehicle.SpeedKmh>5 ||
                (playerController && (!playerController.enabled || !playerController.IsGrounded)) ||
                (_characterController && !_characterController.enabled) || !ChooseSide(vehicle)) return;
            _currentVehicle=vehicle;
            _nearbyVehicle=null;
            _phase=Phase.Approach;
            _clock=0;
            vehicle.SetDriven(true,this);
            PedestrianNPC.NotifyVehicleHijack(vehicle.transform.position,9.5f);
            if (playerController) playerController.enabled=false;
            Vector3 local=vehicle.transform.InverseTransformPoint(transform.position);
            _around = local.x*Side<_width+.32f;
            _waypoint = new Vector3(_stand.x,0, (local.z>0 ? 1 : -1)*(_length+.62f));
        }

        private void BeginExit()
        {
            _phase=Phase.Brake;
            _clock=0;
        }

        private void AdvanceSeat(float dt)
        {
            var v=_currentVehicle;
            if (!v || !v.gameObject.activeInHierarchy || v.IsDestroyed)
            {
                if (v) ExitVehicle();
                else Release(transform.position);
                return;
            }
            var tr=v.transform;
            _clock+=dt;
            if (_phase==Phase.Brake)
            {
                transform.position=v.IsMotorcycle && v.RiderSeatAnchor ? v.RiderSeatAnchor.position : tr.position;
                if (_clock>7 || (Keyboard.current!=null && Keyboard.current.fKey.wasPressedThisFrame))
                { ResetSeat(); return; }
                if (v.SpeedKmh>2f) return;
                if (!ChooseSide(v)) { ResetSeat(); return; }
                _clock=0;
                _phase=Phase.Exit;
                SetPlayerVisible(true);
            }
            if (_phase==Phase.Approach)
            {
                var local=tr.InverseTransformPoint(transform.position);
                if (_around && Mathf.Abs(local.z-_waypoint.z)<.18f && local.x*Side>_width+.31f) _around=false;
                Vector3 goal=_around ? _waypoint : _stand;
                if (_around && local.x*Side<0 && Mathf.Abs(local.z)<_length+.41f)
                    goal.x=-Side*(_width+.5f);
                Vector3 delta=Vector3.ProjectOnPlane(tr.TransformPoint(goal)-transform.position,Vector3.up);
                if (_clock>6 || (Keyboard.current!=null && Keyboard.current.fKey.wasPressedThisFrame))
                { Release(transform.position); return; }
                if (_around || delta.magnitude>.055f)
                {
                    Vector3 step=Vector3.ClampMagnitude(delta,2.2f*dt);
                    var prev=transform.position;
                    if (_characterController) _characterController.Move(step-Vector3.up*dt*2);
                    else transform.position+=step;
                    ApproachSpeed=Vector3.ProjectOnPlane(transform.position-prev,Vector3.up).magnitude/Mathf.Max(dt,.001f);
                    if (delta.sqrMagnitude>.001f)
                        transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(delta),dt*540);
                    return;
                }
                ApproachSpeed=0;
                _clock=0;
                _phase=Phase.Enter;
                _startRot=transform.rotation;
                if (_characterController) _characterController.enabled=false;
            }
            bool entering=_phase==Phase.Enter;
            float duration=v.IsMotorcycle ? (entering?1.32f:1.16f) : (entering?1.94f:1.66f);
            float u=Mathf.Clamp01(_clock/duration);
            PoseSeat(entering?u:1-u);
            if (u<1) return;
            if (!entering) { Release(tr.TransformPoint(_stand)); return; }
            ResetSeat();
            if (!v.IsMotorcycle) SetPlayerVisible(false);
            if (cameraController) cameraController.SetCameraMode(CameraFollowMode.Vehicle,v.CameraTarget,tr);
        }

        private Quaternion _startRot;
        private void Release(Vector3 at)
        {
            ResetSeat();
            if (_currentVehicle) _currentVehicle.SetDriven(false);
            _currentVehicle=null;
            transform.SetPositionAndRotation(at,Quaternion.Euler(0,transform.eulerAngles.y,0));
            SetPlayerVisible(true);
            if (_characterController) _characterController.enabled=true;
            if (playerController) playerController.enabled=true;
            if (cameraController) cameraController.SetCameraMode(CameraFollowMode.OnFoot,playerCameraTarget,transform);
        }

        private void ResetSeat()
        {
            foreach (var d in _door)
                if (d.part) d.part.SetLocalPositionAndRotation(d.pos,d.rot);
            _door.Clear();
            _phase=Phase.Idle;
            ApproachSpeed=0;
        }


        private void FindDoor(Transform tr)
        {
            // Maruti has a common pivot for the glass, trim, mirror and painted panel.
            string maruti=Side>0?"door_rf_dummy":"door_lf_dummy";
            string explorer=Side>0?"door_front_right_closed.smd":"door_front_left_closed.smd";
            string sedan=Side>0?"Door_FR":"Door_FL";
            _hinge=new Vector3(Side*_width,.93f,.76f);
            foreach (var part in tr.GetComponentsInChildren<Transform>())
            {
                if (part.name!=maruti && part.name!=explorer && part.name!=sedan) continue;
                _door.Add((part,part.localPosition,part.localRotation));
                _hinge=part.name==explorer ? new Vector3(Side*.87f,1,.94f) : tr.InverseTransformPoint(part.position);
                break;
            }
            _doorZ=_hinge.z-.61f;
            _handle=new Vector3(_hinge.x,_hinge.y<.8f?.94f:1.03f,_hinge.z-.94f);
        }

        private void PoseSeat(float t)
        {
            SeatTime=t;
            var v=_currentVehicle;
            var tr=v.transform;
            Vector3 pad=tr.TransformPoint(_stand);
            Quaternion start=_phase==Phase.Enter ? _startRot : tr.rotation*Quaternion.Euler(0,-Side*28,0);
            if (v.IsMotorcycle)
            {
                var anchor=v.RiderSeatAnchor ? v.RiderSeatAnchor : tr;
                float settle=Ease(.23f,.89f,t);
                Vector3 plant=pad-tr.right*Side*.31f;
                Vector3 path=Vector3.Lerp(Vector3.Lerp(pad,plant,Ease(0,.31f,t)),anchor.position,settle);
                transform.SetPositionAndRotation(path,Quaternion.Slerp(start,anchor.rotation,Ease(0,.32f,t)));
                return;
            }
            float open=Ease(.09f,.34f,t)*(1-Ease(.76f,.985f,t));
            Quaternion swing=Quaternion.AngleAxis(-Side*65*open,Vector3.up);
            foreach (var d in _door)
            {
                if (!d.part) continue;
                Vector3 closed=tr.InverseTransformPoint(d.part.parent.TransformPoint(d.pos));
                d.part.SetPositionAndRotation(tr.TransformPoint(_hinge+swing*(closed-_hinge)),
                    tr.rotation*swing*Quaternion.Inverse(tr.rotation)*d.part.parent.rotation*d.rot);
            }
            float sit=Ease(.36f,.76f,t);
            float tuck=Ease(.26f,.49f,t)*(1-Ease(.63f,.87f,t));
            DoorHand=tr.TransformPoint(_hinge+swing*(_handle-_hinge+Vector3.forward*(.36f*sit)));
            float height=_length>2.05f?.68f:.59f;
            Vector3 seat=new Vector3(Side*_width*.45f,height,_doorZ-.07f);
            SeatHip=tr.TransformPoint(seat);
            Vector3 pathCar=Vector3.Lerp(pad,SeatHip-tr.up*.94f,sit)
                +tr.forward*(.18f*tuck)-tr.up*(.17f*tuck);
            float yaw=Side*(-40f+125f*Ease(.21f,.45f,t)-85f*Ease(.53f,.83f,t));
            transform.SetPositionAndRotation(pathCar,Quaternion.Slerp(start,tr.rotation*Quaternion.Euler(0,yaw,0),Ease(0,.14f,t)));
        }




        public void ForceExitForRespawn()
        {
            ExitVehicle();
        }

        public void EjectFromVehicle(Vector3 launchVelocity, float crashDamage, float customReenterLock = -1f)
        {
            if (_currentVehicle == null)
            {
                return;
            }

            ResetSeat();
            KeralaVehicleController ejectedVehicle = _currentVehicle;
            Vector3 ejectStartPos = transform.position + Vector3.up * 0.55f;
            Vector3 horizDir = new Vector3(launchVelocity.x, 0f, launchVelocity.z);
            if (horizDir.sqrMagnitude > 0.01f)
            {
                ejectStartPos += horizDir.normalized * 0.65f;
            }

            ejectedVehicle.SetDriven(false);
            _currentVehicle = null;
            _reenterLockUntil = Time.time + (customReenterLock >= 0f ? customReenterLock : reenterCooldownAfterEject);

            transform.position = ejectStartPos;
            if (horizDir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(horizDir.normalized, Vector3.up);
            }
            else
            {
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            }

            SetPlayerVisible(true);
            if (_characterController != null)
            {
                _characterController.enabled = true;
                StartCoroutine(TemporarilyIgnoreVehicleCollision(ejectedVehicle, 0.75f));
            }
            if (playerController != null)
            {
                playerController.enabled = true;
                playerController.LaunchFromBikeCrash(launchVelocity, crashDamage);
            }

            if (cameraController != null)
            {
                cameraController.SetCameraMode(CameraFollowMode.OnFoot, playerCameraTarget, transform);
            }
        }

        private IEnumerator TemporarilyIgnoreVehicleCollision(KeralaVehicleController vehicle, float duration)
        {
            if (_characterController == null || vehicle == null) yield break;
            Collider[] cols = vehicle.GetSolidColliders();
            if (cols == null || cols.Length == 0) yield break;

            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && cols[i].enabled)
                {
                    Physics.IgnoreCollision(_characterController, cols[i], true);
                }
            }

            yield return new WaitForSeconds(duration);

            if (_characterController == null) yield break;
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                {
                    Physics.IgnoreCollision(_characterController, cols[i], false);
                }
            }
        }

        private void ExitVehicle()
        {
            ResetSeat();
            if (_currentVehicle == null)
            {
                return;
            }

            Vector3 exitPos = _currentVehicle.GetSafeExitPosition();
            _currentVehicle.SetDriven(false);
            _currentVehicle = null;

            transform.position = exitPos;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            SetPlayerVisible(true);
            if (_characterController != null) _characterController.enabled = true;
            if (playerController != null) playerController.enabled = true;

            if (cameraController != null)
            {
                cameraController.SetCameraMode(CameraFollowMode.OnFoot, playerCameraTarget, transform);
            }
        }

        public void RefreshRenderers()
        {
            _playerRenderers = GetComponentsInChildren<Renderer>(true);
        }

        private void SetPlayerVisible(bool visible)
        {
            if (_playerRenderers == null || _playerRenderers.Length == 0)
            {
                RefreshRenderers();
            }
            if (_playerRenderers == null) return;
            foreach (Renderer r in _playerRenderers)
            {
                if (r != null)
                {
                    r.enabled = visible;
                }
            }
        }
    }
}
