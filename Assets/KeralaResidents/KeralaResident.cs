using UnityEngine;
using static UnityEngine.Mathf;

namespace KozhikodeOpenWorld.NPC
{
    public sealed class KeralaResident : MonoBehaviour
    {
        public Transform hips, chest, head;
        public Transform[] thighs, calves, feet, arms, elbows;
        public SkinnedMeshRenderer skin;
        public bool longHem;
        Color trouserOrWrap;

        // Each face has a home outfit. Drivers use trouser variants of the same identities.
        static readonly int[] Outfits = {0,0,1,0,1,1,1,0,3,2,3,3,2,2,2,3};
        static readonly float[] Heights = {1.03f,.97f,1.01f,1.055f,.97f,.98f,.93f,1.01f,.94f,.96f,.99f,.93f,.91f,.97f,.89f,.965f};
        static readonly System.Collections.Generic.List<KeralaResident> Visible = new();
        static readonly Mesh[] Wardrobe = new Mesh[16], Seated = new Mesh[8];
        static Material faces;
        int identity = -1;
        public int Identity => identity;
        float stature = 1, maturity;

        static void LoadCast()
        {
            if (faces) return;
            faces = Resources.Load<Material>("KovoorCast/Faces");
            for (int i = 0; i < Wardrobe.Length; i++)
            {
                Wardrobe[i] = Resources.Load<Mesh>("KovoorCast/Local" + i);
                if (i < 8)
                    Seated[i] = Outfits[i] == 0 ? Wardrobe[i] : Resources.Load<Mesh>("KovoorCast/Driver" + i);
            }
        }

        void OnDisable() => Visible.Remove(this);

        void ChooseResident(int serial)
        {
            LoadCast();
            if (identity < 0 && faces)
            {
                int original = 16 + (arms[0].localPosition.x < -.195f ? (longHem ? 1 : 0) : (longHem ? 2 : 3));
                int start = original < 18 ? 0 : 8;
                float best = -1;
                // Prefer unused faces, then the one whose closest double is farthest away.
                for (int j = 0; j < 9; j++)
                {
                    int k = (j + serial % 9) % 9;
                    int candidate = k == 8 ? original : start + k;
                    float score = 1000000;
                    foreach (var other in Visible)
                    {
                        if (!other || other.identity != candidate) continue;
                        float d = (transform.position - other.transform.position).sqrMagnitude;
                        score = Min(score, Min(900000, d));
                    }
                    if (score <= best) continue;
                    best = score;
                    identity = candidate;
                }
                if (identity < 16)
                {
                    bool driver = !owner && identity < 8;
                    var model = driver ? Seated[identity] : Wardrobe[identity];
                    if (!model) identity = original;
                    else
                    {
                        var materials = skin.sharedMaterials;
                        materials[1] = faces;
                        skin.sharedMaterials = materials;
                        skin.sharedMesh = model;
                        int outfit = driver ? 0 : Outfits[identity];
                        longHem = outfit == 1 || outfit == 2;
                        trouserOrWrap = outfit == 1 ? new Color(1,.95f,.82f) : new Color(.17f,.22f,.27f);
                        if (!driver && identity == 2) trouserOrWrap = new Color(.25f,.42f,.58f);
                        if (!driver && identity == 5) trouserOrWrap = new Color(.42f,.37f,.32f);
                        stature = Heights[identity];
                        maturity = identity == 4 || identity == 6 || identity == 12 || identity == 14 ? 1 : 0;
                    }
                }
            }
            if (!Visible.Contains(this)) Visible.Add(this);
        }


        void Awake()
        {
            trouserOrWrap = skin.sharedMaterials[3].GetColor("_BaseColor");
        }
        readonly Transform[] gestures = new Transform[2];
        PedestrianNPC owner;
        Vector3 previous;
        float phase, weight, seed;
        bool seated;

        void OnEnable()
        {
            owner = GetComponentInParent<PedestrianNPC>();
            previous = transform.position; previousHeading = transform.rotation;
            if (!owner) return;
            gestures[0] = owner.transform.Find("LeftArmPivot");
            gestures[1] = owner.transform.Find("RightArmPivot");
            Style(GetHashCode() & 1023);
        }

        static readonly Color[] Fabrics =
        {
            new Color(.47f,.59f,.70f), new Color(.64f,.39f,.31f),
            new Color(.14f,.49f,.46f), new Color(.84f,.54f,.31f),
            new Color(.51f,.29f,.37f), new Color(.27f,.45f,.54f),
            new Color(.84f,.78f,.64f), new Color(.38f,.32f,.53f)
        };

        public void Style(int index)
        {
            if (!Application.isPlaying) Awake();
            if (Application.isPlaying) ChooseResident(index & int.MaxValue);
            index = (index + 31 * (identity + 1)) & int.MaxValue;
            seed = (index * .618034f) % 1f;
            phase = seed;
            var block = new MaterialPropertyBlock();
            block.SetVector("_BaseMap_ST", new Vector4(1, 1, 0, (index & 7) / 8f));
            skin.SetPropertyBlock(block, 0);
            block.Clear();
            block.SetColor("_BaseColor", Fabrics[index & 7]);
            skin.SetPropertyBlock(block, 2);
            block.Clear();
            float tone = .72f + seed * .26f;
            block.SetColor("_BaseColor", new Color(tone, tone * .96f, tone * .93f));
            skin.SetPropertyBlock(block, 1);
            block.Clear();
            block.SetColor("_BaseColor", trouserOrWrap);
            skin.SetPropertyBlock(block, 3);
            if (owner) transform.localScale = new Vector3(.95f + .1f * seed, stature * (.985f + .03f * seed), .96f + .08f * seed);
        }

        public void Seat(bool bike)
        {
            seated = true; motorbike = bike;
            hips.localPosition = Vector3.up * .828f;
            chest.localRotation = Quaternion.Euler(bike ? 13 : 6, 0, 0);
            head.localRotation = Quaternion.Euler(-6, 0, 0);
            for (int i = 0; i < 2; i++)
            {
                int s = i * 2 - 1;
                thighs[i].localRotation = Quaternion.Euler(bike ? -63 : -81, 0, s * 13);
                calves[i].localRotation = Quaternion.Euler(bike ? 89 : 75, 0, -s * 9);
                feet[i].localRotation = Quaternion.Euler(bike ? -21 : 6, 0, 0);
                arms[i].localRotation = Quaternion.Euler(bike ? -64 : -53, 0, s * 7);
                elbows[i].localRotation = Quaternion.Euler(-30, 0, 0);
            }
        }

        float turn, cadenceSpeed;
        Quaternion previousHeading;
        bool motorbike;

        // Short lid closure with a slower reopening. Each resident has a different rhythm.
        public void Expression(float time, float smile, float alert, bool eyesClosed = false)
        {
            if (skin.sharedMesh.blendShapeCount < 3) return;
            float t = Repeat(time + seed * 13, 3.2f + seed * 2.1f);
            float blink = t < .076f ? SmoothStep(0, 1, t / .076f) : SmoothStep(1, 0, (t - .076f) / .135f);
            skin.SetBlendShapeWeight(0, eyesClosed ? 100 : blink * 100);
            skin.SetBlendShapeWeight(1, Clamp01(smile) * 100);
            skin.SetBlendShapeWeight(2, Clamp01(alert) * 100);
        }

        static float Pulse(float time, float period, float duration)
        {
            float t = Repeat(time, period);
            return SmoothStep(0, 1, t / .45f) * SmoothStep(1, 0, (t - duration) / .68f);
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0) return;
            float time = Time.time + seed * 19;
            if (seated)
            {
                float check = Pulse(time, 5.8f + seed, .85f);
                head.localRotation = Quaternion.Euler(-6 + Sin(time * 2), check * Sin(time * .41f) * 14, 0);
                chest.localRotation = Quaternion.Euler((motorbike ? 13 : 6) + .38f * Sin(time * 2), 0, 0);
                Expression(time, 0, check * .35f);
                return;
            }
            if (!owner) return;
            Vector3 delta = transform.position - previous;
            previous = transform.position;
            delta.y = 0;
            float dt = Time.deltaTime;
            float distance = delta.magnitude / Max(.01f, transform.lossyScale.y);
            float yaw = Vector3.SignedAngle(previousHeading * Vector3.forward, transform.forward, Vector3.up);
            previousHeading = transform.rotation;
            if (owner.IsKnockedDown)
            {
                weight = turn = cadenceSpeed = 0;
                Pose(0, 0, 0, 1.25f, 0);
                Expression(time, 0, 0, true);
                return;
            }
            if (distance > .6f) distance = 0;
            turn = Lerp(turn, Clamp(yaw / dt * .095f, -16, 16), 1 - Exp(-7 * dt));
            cadenceSpeed = Lerp(cadenceSpeed, distance / dt, 1 - Exp(-10 * dt));
            weight = MoveTowards(weight, Clamp01(cadenceSpeed / .61f), dt * 5);
            float run = Clamp01((cadenceSpeed - 1.85f) * .55f);
            float stride = (longHem ? 1.11f : 1.27f) * (.96f + .07f * seed - .075f * maturity) + run * .29f;
            phase = Repeat(phase + distance / stride, 1);
            Pose(phase, weight, time, stride, run);
        }

        public void Pose(float cycle, float amount, float time, float stride, float run)
        {
            float angle = cycle * PI * 2;
            float swing = Cos(angle) * amount, sway = Sin(angle) * amount;
            float idle = 1 - amount;
            float rest = idle * Sin(time * .74f);
            float breath = Sin(time * (1.59f + seed * .39f));
            float glance = Pulse(time, 4.9f + seed * 2, 1.18f) * Sin(time * .48f + seed);
            float height = .924f - amount * (.028f + .029f * Cos(2 * angle)) - run * .04f;
            float yaw = swing * 4.3f;
            float lean = sway * 1.65f + rest * 1.8f;
            hips.localPosition = new Vector3(-.023f * sway + .027f * rest, height, 0);
            hips.localRotation = Quaternion.Euler(0, yaw, lean);
            chest.localRotation = Quaternion.Euler(maturity * 4 + 2.8f * amount + run * 10 + breath * .78f,
                -yaw * 2.15f + turn * .38f + glance * 3, -lean * 1.7f - turn * .19f);
            head.localRotation = Quaternion.Euler(-maturity * 2 - run * 6 + Sin(time * 1.7f) + .78f * sway,
                yaw + glance * (16 + idle * 8) + turn * .73f, lean * .52f - glance * 2);
            if (owner)
            {
                head.localRotation *= Quaternion.Euler(owner.SocialNod,owner.SocialYaw*.82f,0);
                chest.localRotation *= Quaternion.Euler(0,owner.SocialYaw*.18f,0);
            }
            Expression(time, Max(owner ? owner.SocialSmile : 0, Pulse(time + 2, 8 + seed * 3, 1.52f) * (.44f + idle * .48f) * (1 - run)),
                Max(owner ? owner.SocialAlert : 0,Max(run, Abs(glance) * .65f)));
            for (int i = 0; i < 2; i++)
            {
                float side = i * 2 - 1;
                float p = Repeat(cycle + i * .5f, 1);
                float t = Max(0, 2 * p - 1);
                float z = stride * .25f * amount * (p < .5f ? 1 - 4 * p : SmoothStep(-1, 1, t));
                z += side * (.093f * Sin(yaw * Deg2Rad) + idle * .041f);
                float lift = Sin(t * PI) * amount;
                float pitch = lift * (28 - 45 * t) + 9 * amount * BellCurve(p - .5f, .075f);
                float drop = height + side * .093f * Sin(lean * Deg2Rad) - .09f
                    - lift * (.059f + .125f * run) * (1.34f - .76f * t) - .16f * Max(0, Sin(pitch * Deg2Rad));
                float bend = Acos(Clamp01(Sqrt(z*z + drop*drop) / .84f)) * Rad2Deg;
                float thigh = -Atan2(z, drop) * Rad2Deg - bend;
                thighs[i].localRotation = Quaternion.Inverse(hips.localRotation) * Quaternion.Euler(thigh, side * 4, 0);
                calves[i].localRotation = Quaternion.Euler(2 * bend, 0, 0);
                feet[i].localRotation = Quaternion.Euler(pitch - thigh - 2 * bend, 0, 0);
                float arm = Cos(p * 2 * PI - .22f) * amount;
                if (owner && owner.TryGetCustomArmPose(i, out Quaternion customUpper, out float customElbow))
                {
                    arms[i].localRotation = customUpper;
                    elbows[i].localRotation = Quaternion.Euler(customElbow, 0, -side * 3);
                }
                else
                {
                    bool gesture = gestures[i] && Quaternion.Angle(gestures[i].localRotation, Quaternion.identity) > 35;
                    arms[i].localRotation = gesture ? gestures[i].localRotation :
                        Quaternion.Euler(7 + arm * (12 + seed * 4 + 16 * run) + idle * Sin(time + i) * 2,
                            side * -5, side * (4.5f + arm * 1.6f) + lean);
                    elbows[i].localRotation = Quaternion.Euler(gesture ? -32 : -17 + 7 * arm - run * 43 + breath * 1.8f, 0, -side * 3);
                }
            }
        }

        static float BellCurve(float x, float width) => Exp(-x*x / (width*width));
    }
}
