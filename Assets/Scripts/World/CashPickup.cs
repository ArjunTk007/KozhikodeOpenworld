using KozhikodeOpenWorld.Player;
using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Spinning GTA-style cash pickup dropped by defeated NPCs. Adds INR to PlayerStatsAndWanted.
    /// </summary>
    public class CashPickup : MonoBehaviour
    {
        [SerializeField] private int cashAmount = 100;
        [SerializeField] private float collectRadius = 1.9f;
        [SerializeField] private float lifetimeSeconds = 35f;

        private float _age;
        private Transform _player;

        private static AudioClip _pickupChime;
        private static Material _sharedCashMat;

        public static CashPickup Spawn(Vector3 position, int amount)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"CashPickup_{amount}";
            go.transform.position = position + Vector3.up * 0.45f;
            go.transform.localScale = new Vector3(0.45f, 0.24f, 0.22f);

            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            if (_sharedCashMat == null)
            {
                _sharedCashMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                _sharedCashMat.SetColor("_BaseColor", new Color(0.18f, 0.85f, 0.30f, 1f));
                _sharedCashMat.EnableKeyword("_EMISSION");
                _sharedCashMat.SetColor("_EmissionColor", new Color(0.10f, 0.55f, 0.16f, 1f));
            }
            go.GetComponent<MeshRenderer>().sharedMaterial = _sharedCashMat;

            CashPickup pickup = go.AddComponent<CashPickup>();
            pickup.cashAmount = amount;
            return pickup;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= lifetimeSeconds)
            {
                Destroy(gameObject);
                return;
            }

            transform.Rotate(0f, 130f * Time.deltaTime, 0f);

            if (_player == null && PlayerStatsAndWanted.Instance != null)
            {
                _player = PlayerStatsAndWanted.Instance.transform;
            }

            if (_player != null && (_player.position - transform.position).sqrMagnitude <= collectRadius * collectRadius)
            {
                PlayerStatsAndWanted.Instance.AddCash(cashAmount);
                PlayPickupSound(_player.position);
                Destroy(gameObject);
            }
        }

        private static void PlayPickupSound(Vector3 pos)
        {
            if (_pickupChime == null)
            {
                const int sr = 22050;
                int len = sr / 6;
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float freq = i < len / 2 ? 780f : 1120f;
                    float env = Mathf.Exp(-t * 14f);
                    data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.4f;
                }
                _pickupChime = AudioClip.Create("ProceduralCashChime", len, 1, sr, false);
                _pickupChime.SetData(data, 0);
            }

            AudioSource.PlayClipAtPoint(_pickupChime, pos, 0.7f);
        }
    }
}
