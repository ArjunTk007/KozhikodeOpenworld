using System.Collections.Generic;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.UI;

namespace KozhikodeOpenWorld.UI
{
    /// <summary>
    /// Updates the GTA San Andreas / IV style UGUI HUD: Health & Armor bars,
    /// Cash (INR), 5 Wanted Stars, Kozhikode neighborhood banner, speedometer, and prompts.
    /// </summary>
    public class GtaHudManager : MonoBehaviour
    {
        [Header("Player & World References")]
        [SerializeField] private PlayerStatsAndWanted playerStats;
        [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
        [SerializeField] private PlayerCombatController combatController;
        [SerializeField] private TimeOfDayManager timeManager;
        [SerializeField] private KeralaWeatherManager weatherManager;

        [Header("UI Elements")]
        [SerializeField] private Image healthFill;
        [SerializeField] private Image armorFill;
        [SerializeField] private Text cashText;
        [SerializeField] private Text locationTimeText;
        [SerializeField] private Text weaponAmmoText;
        [SerializeField] private GameObject crosshairObject;
        [SerializeField] private List<Image> wantedStarIcons = new List<Image>();
        [SerializeField] private GameObject vehiclePanel;
        [SerializeField] private Text vehicleNameText;
        [SerializeField] private Text speedText;
        [SerializeField] private Image rpmFill;
        [SerializeField] private Text rpmText;
        [SerializeField] private GameObject promptPanel;
        [SerializeField] private Text promptText;

        private GameObject _bannerPanel;
        private Text _bannerTitleText;
        private Text _bannerSubtitleText;
        private float _bannerHideTime;

        private GameObject _outcomeOverlayPanel;
        private CanvasGroup _outcomeCanvasGroup;
        private Image _outcomeBackdrop;
        private Text _outcomeTitleText;
        private Text _outcomeSubtitleText;
        private float _outcomeHideTime;
        private float _outcomeFadeInStart;
        private float _hitmarkerUntil;
        private RectTransform _rpmRedlineZone;
        private GameObject _bustMeterPanel;
        private Image _bustMeterFill;
        private Image _bustMeterBorder;
        private Text _bustMeterLabel;
        private float _bustProgress;

        private void Awake()
        {
            if (playerStats == null) playerStats = PlayerStatsAndWanted.Instance;
            if (playerStats != null)
            {
                if (vehicleInteractor == null) vehicleInteractor = playerStats.GetComponent<PlayerVehicleInteractor>();
                if (combatController == null) combatController = playerStats.GetComponent<PlayerCombatController>();
            }
            if (timeManager == null) timeManager = FindFirstObjectByType<TimeOfDayManager>();
            if (weatherManager == null) weatherManager = FindFirstObjectByType<KeralaWeatherManager>();

            EnsureRpmGauge();
            EnsureCombatHudElements();
            EnsureToastBanner();
            EnsureOutcomeOverlay();
            EnsureBustMeter();
        }

        public void SetBustProgress(float progress01)
        {
            _bustProgress = Mathf.Clamp01(progress01);
            if (_bustMeterPanel == null && _bustProgress > 0.01f)
            {
                EnsureBustMeter();
            }
            if (_bustMeterPanel == null) return;

            bool show = _bustProgress > 0.01f;
            if (_bustMeterPanel.activeSelf != show) _bustMeterPanel.SetActive(show);
            if (!show) return;

            if (_bustMeterFill != null)
            {
                RectTransform fillRt = _bustMeterFill.rectTransform;
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = new Vector2(_bustProgress, 1f);
                fillRt.offsetMin = Vector2.zero;
                fillRt.offsetMax = Vector2.zero;
                bool flashRed = Mathf.FloorToInt(Time.unscaledTime * 9f) % 2 == 0;
                Color activeCol = flashRed ? new Color(0.95f, 0.22f, 0.22f, 0.95f) : new Color(0.20f, 0.56f, 1.0f, 0.95f);
                _bustMeterFill.color = activeCol;
                if (_bustMeterBorder != null) _bustMeterBorder.color = activeCol;
                if (_bustMeterLabel != null)
                {
                    _bustMeterLabel.text = _bustProgress > 0.72f ? "BUSTED — MOVE!" : "POLICE BUSTING YOU";
                }
            }
        }

        public void FlashCrosshairHit()
        {
            _hitmarkerUntil = Time.unscaledTime + 0.16f;
        }

        public void ShowOutcomeOverlay(string title, string subtitle, Color accentColor, float durationSeconds = 2.8f)
        {
            EnsureOutcomeOverlay();
            if (_outcomeOverlayPanel == null) return;

            if (_outcomeBackdrop != null)
            {
                _outcomeBackdrop.color = new Color(accentColor.r * 0.16f, accentColor.g * 0.16f, accentColor.b * 0.18f, 0.78f);
            }
            if (_outcomeTitleText != null)
            {
                _outcomeTitleText.text = title;
                _outcomeTitleText.color = accentColor;
            }
            if (_outcomeSubtitleText != null)
            {
                _outcomeSubtitleText.text = subtitle;
            }

            _outcomeFadeInStart = Time.unscaledTime;
            _outcomeHideTime = Time.unscaledTime + durationSeconds;
            if (_outcomeCanvasGroup != null) _outcomeCanvasGroup.alpha = 0.05f;
            _outcomeOverlayPanel.transform.SetAsLastSibling();
            _outcomeOverlayPanel.SetActive(true);
        }

        public void HideOutcomeOverlay()
        {
            if (_outcomeOverlayPanel != null)
            {
                _outcomeOverlayPanel.SetActive(false);
            }
        }

        public void ShowBanner(string title, string subtitle, float durationSeconds = 3.4f)
        {
            EnsureToastBanner();
            if (_bannerPanel == null) return;

            if (_bannerTitleText != null) _bannerTitleText.text = title;
            if (_bannerSubtitleText != null) _bannerSubtitleText.text = subtitle;
            _bannerPanel.SetActive(true);
            _bannerHideTime = Time.unscaledTime + durationSeconds;
        }

        private void Update()
        {
            if (playerStats == null)
            {
                playerStats = PlayerStatsAndWanted.Instance;
                if (playerStats != null)
                {
                    vehicleInteractor = playerStats.GetComponent<PlayerVehicleInteractor>();
                    combatController = playerStats.GetComponent<PlayerCombatController>();
                }
            }

            if (playerStats == null) return;

            UpdateVitalsAndCash();
            UpdateWantedStars();
            UpdateLocationAndVehicle();
            UpdateWeaponHud();


            if (_bannerPanel != null && _bannerPanel.activeSelf && Time.unscaledTime >= _bannerHideTime)
            {
                _bannerPanel.SetActive(false);
            }

            if (_outcomeOverlayPanel != null && _outcomeOverlayPanel.activeSelf)
            {
                if (_outcomeCanvasGroup != null)
                {
                    float t = Mathf.Clamp01((Time.unscaledTime - _outcomeFadeInStart) / 0.45f);
                    _outcomeCanvasGroup.alpha = t;
                }
                if (Time.unscaledTime >= _outcomeHideTime)
                {
                    _outcomeOverlayPanel.SetActive(false);
                }
            }
        }

        private void UpdateVitalsAndCash()
        {
            if (healthFill != null)
            {
                healthFill.fillAmount = Mathf.Clamp01(playerStats.Health / Mathf.Max(1f, playerStats.MaxHealth));
            }

            if (armorFill != null)
            {
                armorFill.fillAmount = Mathf.Clamp01(playerStats.Armor / Mathf.Max(1f, playerStats.MaxArmor));
            }

            if (cashText != null)
            {
                cashText.text = $"₹ {playerStats.CashInr:N0}";
            }
        }

        private void UpdateWantedStars()
        {
            int stars = playerStats.WantedStars;
            bool flashVisible = !playerStats.IsWantedFlashing || (Mathf.FloorToInt(Time.time * 4f) % 2 == 0);

            for (int i = 0; i < wantedStarIcons.Count; i++)
            {
                Image star = wantedStarIcons[i];
                if (star == null) continue;

                bool active = i < stars;
                if (active)
                {
                    star.color = flashVisible
                        ? new Color(1.0f, 0.84f, 0.18f, 1f)
                        : new Color(1.0f, 0.84f, 0.18f, 0.25f);
                }
                else
                {
                    star.color = new Color(0.18f, 0.20f, 0.24f, 0.55f);
                }
            }
        }

        private void UpdateLocationAndVehicle()
        {
            KeralaVehicleController driving = vehicleInteractor != null ? vehicleInteractor.CurrentVehicle : null;
            Vector3 pos = driving != null ? driving.transform.position : playerStats.transform.position;

            if (locationTimeText != null)
            {
                string district = ResolveKozhikodeNeighborhood(pos);
                string time = timeManager != null ? timeManager.GetFormattedTime() : "10:30 AM";
                string weather = weatherManager != null ? weatherManager.GetWeatherDisplayName() : "Sunshine";
                locationTimeText.text = $"{district}  •  {time}  •  {weather}";
            }

            if (vehiclePanel != null)
            {
                bool showVehicle = driving != null;
                if (vehiclePanel.activeSelf != showVehicle) vehiclePanel.SetActive(showVehicle);

                if (showVehicle)
                {
                    if (vehicleNameText != null) vehicleNameText.text = driving.VehicleName.ToUpperInvariant();
                    if (speedText != null) speedText.text = $"{Mathf.RoundToInt(driving.SpeedKmh)} KM/H";

                    float gaugeNorm = driving.GaugeRpmNormalized;
                    float redlineStartNorm = Mathf.Clamp01(driving.VehicleRedlineRpm / Mathf.Max(1000f, driving.GaugeMaxRpm));

                    if (_rpmRedlineZone != null)
                    {
                        _rpmRedlineZone.anchorMin = new Vector2(redlineStartNorm, 0f);
                        _rpmRedlineZone.anchorMax = new Vector2(1f, 1f);
                        _rpmRedlineZone.offsetMin = Vector2.zero;
                        _rpmRedlineZone.offsetMax = Vector2.zero;
                    }

                    if (rpmFill != null)
                    {
                        rpmFill.fillAmount = gaugeNorm;
                        bool inRedline = driving.EngineRpm >= driving.VehicleRedlineRpm * 0.92f;
                        rpmFill.color = inRedline ? new Color(0.95f, 0.20f, 0.16f)
                                      : gaugeNorm > redlineStartNorm * 0.72f ? new Color(0.98f, 0.76f, 0.18f)
                                      : new Color(0.24f, 0.85f, 0.55f);
                    }

                    if (rpmText != null)
                    {
                        string gearLabel = driving.CurrentGear < 0 ? "R"
                                         : driving.CurrentGear == 0 ? "N"
                                         : $"G{driving.CurrentGear}/{driving.ForwardGearCount}";
                        int roundedRpm = Mathf.RoundToInt(driving.EngineRpm / 50f) * 50;
                        float maxK = driving.GaugeMaxRpm / 1000f;
                        string maxLabel = Mathf.Abs(maxK - Mathf.Round(maxK)) < 0.05f ? $"{Mathf.RoundToInt(maxK)}K" : $"{maxK:F1}K";
                        rpmText.text = $"{gearLabel}  •  {roundedRpm:N0} / {maxLabel} RPM";
                    }
                }
            }
        }

        private void EnsureRpmGauge()
        {
            if (vehiclePanel == null) return;

            RectTransform vpRect = vehiclePanel.GetComponent<RectTransform>();
            vpRect.sizeDelta = new Vector2(360f, 102f);

            if (vehicleNameText != null)
            {
                RectTransform nr = vehicleNameText.rectTransform;
                nr.anchorMin = new Vector2(0f, 0.68f); nr.anchorMax = new Vector2(1f, 1f);
                nr.offsetMin = new Vector2(12f, 0f); nr.offsetMax = new Vector2(-14f, -4f);
            }

            if (speedText != null)
            {
                RectTransform sr = speedText.rectTransform;
                sr.anchorMin = new Vector2(0.62f, 0.26f); sr.anchorMax = new Vector2(1f, 0.70f);
                sr.offsetMin = new Vector2(0f, 0f); sr.offsetMax = new Vector2(-14f, 0f);
            }

            Texture2D whiteTex = Texture2D.whiteTexture;
            Sprite whiteSprite = Sprite.Create(whiteTex, new Rect(0f, 0f, whiteTex.width, whiteTex.height), new Vector2(0.5f, 0.5f));
            Font font = vehicleNameText != null ? vehicleNameText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (rpmText == null)
            {
                GameObject txtGo = new GameObject("RpmText");
                txtGo.transform.SetParent(vehiclePanel.transform, false);
                rpmText = txtGo.AddComponent<Text>();
                rpmText.font = font;
                rpmText.fontSize = 14;
                rpmText.fontStyle = FontStyle.Bold;
                rpmText.color = new Color(0.84f, 0.88f, 0.94f);
                rpmText.alignment = TextAnchor.MiddleLeft;
                rpmText.text = "G1/4  •  900 RPM";
            }

            RectTransform rt = rpmText.rectTransform;
            rt.anchorMin = new Vector2(0f, 0.26f); rt.anchorMax = new Vector2(0.63f, 0.68f);
            rt.offsetMin = new Vector2(14f, 0f); rt.offsetMax = Vector2.zero;

            if (rpmFill == null)
            {
                GameObject bgGo = new GameObject("RpmBar_BG");
                bgGo.transform.SetParent(vehiclePanel.transform, false);
                Image bgImg = bgGo.AddComponent<Image>();
                bgImg.sprite = whiteSprite;
                bgImg.color = new Color(0.14f, 0.16f, 0.20f, 0.9f);
                RectTransform bgRt = bgImg.rectTransform;
                bgRt.anchorMin = new Vector2(0f, 0f); bgRt.anchorMax = new Vector2(1f, 0f);
                bgRt.pivot = new Vector2(0.5f, 0f);
                bgRt.anchoredPosition = new Vector2(0f, 10f);
                bgRt.sizeDelta = new Vector2(-28f, 10f);

                GameObject fillGo = new GameObject("RpmBar_Fill");
                fillGo.transform.SetParent(bgGo.transform, false);
                rpmFill = fillGo.AddComponent<Image>();
                rpmFill.sprite = whiteSprite;
                rpmFill.type = Image.Type.Filled;
                rpmFill.fillMethod = Image.FillMethod.Horizontal;
                rpmFill.color = new Color(0.24f, 0.85f, 0.55f);
                RectTransform fillRt = rpmFill.rectTransform;
                fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = Vector2.zero; fillRt.offsetMax = Vector2.zero;
            }

            Transform barBg = rpmFill.transform.parent;
            if (barBg != null && _rpmRedlineZone == null)
            {
                Transform existingRed = barBg.Find("RpmBar_RedlineZone");
                if (existingRed != null)
                {
                    _rpmRedlineZone = existingRed.GetComponent<RectTransform>();
                }
                else
                {
                    GameObject redGo = new GameObject("RpmBar_RedlineZone");
                    redGo.transform.SetParent(barBg, false);
                    Image redImg = redGo.AddComponent<Image>();
                    redImg.sprite = whiteSprite;
                    redImg.color = new Color(0.92f, 0.18f, 0.16f, 0.38f);
                    _rpmRedlineZone = redImg.rectTransform;
                    _rpmRedlineZone.anchorMin = new Vector2(0.86f, 0f);
                    _rpmRedlineZone.anchorMax = new Vector2(1f, 1f);
                    _rpmRedlineZone.offsetMin = Vector2.zero;
                    _rpmRedlineZone.offsetMax = Vector2.zero;

                    for (int t = 1; t <= 3; t++)
                    {
                        GameObject tickGo = new GameObject($"RpmTick_{t}");
                        tickGo.transform.SetParent(barBg, false);
                        Image tickImg = tickGo.AddComponent<Image>();
                        tickImg.sprite = whiteSprite;
                        tickImg.color = new Color(0.05f, 0.06f, 0.08f, 0.55f);
                        RectTransform tickRt = tickImg.rectTransform;
                        float frac = t * 0.25f;
                        tickRt.anchorMin = new Vector2(frac, 0f);
                        tickRt.anchorMax = new Vector2(frac, 1f);
                        tickRt.sizeDelta = new Vector2(2f, 0f);
                    }
                }
            }
        }

        private void UpdateWeaponHud()
        {
            if (combatController == null && playerStats != null)
            {
                combatController = playerStats.GetComponent<PlayerCombatController>();
            }
            if (combatController == null) return;

            bool driving = vehicleInteractor != null && vehicleInteractor.CurrentVehicle != null;
            if (weaponAmmoText != null)
            {
                weaponAmmoText.gameObject.SetActive(!driving);
                if (!driving) weaponAmmoText.text = combatController.GetHudWeaponText();
            }

            if (crosshairObject != null)
            {
                bool showCrosshair = !driving && combatController.ActiveSlot != WeaponSlot.Fists && Cursor.lockState == CursorLockMode.Locked;
                if (crosshairObject.activeSelf != showCrosshair) crosshairObject.SetActive(showCrosshair);

                if (showCrosshair)
                {
                    bool hitActive = Time.unscaledTime < _hitmarkerUntil;
                    float scale = hitActive ? 1.38f : (combatController.IsAiming ? 0.72f : 1.0f);
                    crosshairObject.transform.localScale = new Vector3(scale, scale, 1f);
                    Color chCol = hitActive ? new Color(1.0f, 0.28f, 0.24f, 1f) : new Color(1f, 1f, 1f, 0.9f);
                    foreach (Image img in crosshairObject.GetComponentsInChildren<Image>(true))
                    {
                        img.color = chCol;
                    }
                }
            }
        }

        private void EnsureCombatHudElements()
        {
            Font font = locationTimeText != null ? locationTimeText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (weaponAmmoText == null && locationTimeText != null)
            {
                GameObject wGo = new GameObject("WeaponAmmoText");
                wGo.transform.SetParent(locationTimeText.transform.parent, false);
                weaponAmmoText = wGo.AddComponent<Text>();
                weaponAmmoText.font = font;
                weaponAmmoText.fontSize = 18;
                weaponAmmoText.fontStyle = FontStyle.Bold;
                weaponAmmoText.color = new Color(0.95f, 0.84f, 0.32f);
                weaponAmmoText.alignment = TextAnchor.MiddleRight;

                Shadow sh = wGo.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
                sh.effectDistance = new Vector2(1.5f, -1.5f);

                RectTransform rt = weaponAmmoText.rectTransform;
                rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 1f);
                rt.anchoredPosition = new Vector2(0f, -116f);
                rt.sizeDelta = new Vector2(0f, 28f);
            }

            if (crosshairObject == null)
            {
                GameObject chGo = new GameObject("Crosshair");
                chGo.transform.SetParent(transform, false);
                RectTransform chRt = chGo.AddComponent<RectTransform>();
                chRt.anchorMin = new Vector2(0.5f, 0.5f);
                chRt.anchorMax = new Vector2(0.5f, 0.5f);
                chRt.pivot = new Vector2(0.5f, 0.5f);
                chRt.anchoredPosition = Vector2.zero;
                chRt.sizeDelta = new Vector2(24f, 24f);

                CreateCrosshairLine(chGo.transform, new Vector2(0f, 7f), new Vector2(2f, 6f));
                CreateCrosshairLine(chGo.transform, new Vector2(0f, -7f), new Vector2(2f, 6f));
                CreateCrosshairLine(chGo.transform, new Vector2(-7f, 0f), new Vector2(6f, 2f));
                CreateCrosshairLine(chGo.transform, new Vector2(7f, 0f), new Vector2(6f, 2f));
                CreateCrosshairLine(chGo.transform, Vector2.zero, new Vector2(2f, 2f));

                chGo.SetActive(false);
                crosshairObject = chGo;
            }
        }

        private static void CreateCrosshairLine(Transform parent, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject("Line");
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.9f);
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private Text _streetText;
        private void LateUpdate()
        {
            if (!playerStats) return;
            UpdateContextPrompt();
            string line = NPC.PedestrianNPC.StreetLine();
            if (line == null || (_outcomeOverlayPanel && _outcomeOverlayPanel.activeSelf))
            {
                if (_streetText) _streetText.enabled=false;
                return;
            }
            if (!_streetText)
            {
                var go = new GameObject("Street dialogue",typeof(RectTransform));
                go.transform.SetParent(transform,false);
                _streetText=go.AddComponent<Text>();
                _streetText.font=locationTimeText ? locationTimeText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _streetText.fontSize=23;
                _streetText.alignment=TextAnchor.MiddleCenter;
                _streetText.raycastTarget=false;
                _streetText.color=Color.white;
                var rect=_streetText.rectTransform;
                rect.anchorMin=new Vector2(.19f,.164f);
                rect.anchorMax=new Vector2(.81f,.164f);
                rect.sizeDelta=new Vector2(0,72);
                rect.anchoredPosition=Vector2.zero;
                var outline=go.AddComponent<Outline>();
                outline.effectColor=new Color(0,0,0,.94f);
                outline.effectDistance=new Vector2(1.6f,-1.6f);
            }
            _streetText.enabled=true;
            _streetText.text=line;
        }

        private void UpdateContextPrompt()
        {
            if (promptPanel == null || promptText == null) return;

            KeralaVehicleController driving = vehicleInteractor != null ? vehicleInteractor.CurrentVehicle : null;
            if (driving != null)
            {
                promptPanel.SetActive(false);
                return;
            }

            InteriorPortal portal = InteriorPortal.ActivePromptPortal;
            KeralaVehicleController nearby = vehicleInteractor != null ? vehicleInteractor.NearbyVehicle : null;
            SafeHouseSaveSpot saveSpot = SafeHouseSaveSpot.ActiveSaveSpot;

            if (saveSpot != null)
            {
                promptPanel.SetActive(true);
                promptText.text = "Press  [ G ]  to Rest & Save Game";
            }
            else if (portal != null)
            {
                promptPanel.SetActive(true);
                promptText.text = $"Press  [ E ]  to {portal.PromptLabel}";
            }
            else if (NPC.PedestrianNPC.CanGreet)
            {
                promptPanel.SetActive(true);
                promptText.text="Press  [ Y ]  to greet";
            }
            else if (nearby != null)
            {
                promptPanel.SetActive(true);
                promptText.text = $"Press  [ F ]  to drive {nearby.VehicleName}";
            }
            else
            {
                promptPanel.SetActive(false);
            }
        }

        private void EnsureToastBanner()
        {
            if (_bannerPanel != null) return;

            Font font = locationTimeText != null ? locationTimeText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject panelGo = new GameObject("TopToastBanner");
            panelGo.transform.SetParent(transform, false);
            Image bg = panelGo.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.06f, 0.08f, 0.84f);
            bg.raycastTarget = false;

            RectTransform pRt = bg.rectTransform;
            pRt.anchorMin = new Vector2(0.5f, 1f);
            pRt.anchorMax = new Vector2(0.5f, 1f);
            pRt.pivot = new Vector2(0.5f, 1f);
            pRt.anchoredPosition = new Vector2(0f, -26f);
            pRt.sizeDelta = new Vector2(460f, 66f);

            GameObject titleGo = new GameObject("BannerTitle");
            titleGo.transform.SetParent(panelGo.transform, false);
            _bannerTitleText = titleGo.AddComponent<Text>();
            _bannerTitleText.font = font;
            _bannerTitleText.fontSize = 20;
            _bannerTitleText.fontStyle = FontStyle.Bold;
            _bannerTitleText.color = new Color(0.98f, 0.82f, 0.22f);
            _bannerTitleText.alignment = TextAnchor.MiddleCenter;
            RectTransform tRt = _bannerTitleText.rectTransform;
            tRt.anchorMin = new Vector2(0f, 0.45f); tRt.anchorMax = new Vector2(1f, 1f);
            tRt.offsetMin = new Vector2(12f, 0f); tRt.offsetMax = new Vector2(-12f, -4f);

            GameObject subGo = new GameObject("BannerSubtitle");
            subGo.transform.SetParent(panelGo.transform, false);
            _bannerSubtitleText = subGo.AddComponent<Text>();
            _bannerSubtitleText.font = font;
            _bannerSubtitleText.fontSize = 14;
            _bannerSubtitleText.color = new Color(0.88f, 0.90f, 0.94f);
            _bannerSubtitleText.alignment = TextAnchor.MiddleCenter;
            RectTransform sRt = _bannerSubtitleText.rectTransform;
            sRt.anchorMin = new Vector2(0f, 0f); sRt.anchorMax = new Vector2(1f, 0.48f);
            sRt.offsetMin = new Vector2(12f, 4f); sRt.offsetMax = new Vector2(-12f, 0f);

            panelGo.SetActive(false);
            _bannerPanel = panelGo;
        }

        private void EnsureOutcomeOverlay()
        {
            if (_outcomeOverlayPanel != null) return;

            Font font = locationTimeText != null ? locationTimeText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject overlayGo = new GameObject("OutcomeOverlay");
            overlayGo.transform.SetParent(transform, false);
            _outcomeCanvasGroup = overlayGo.AddComponent<CanvasGroup>();
            _outcomeCanvasGroup.blocksRaycasts = false;
            _outcomeCanvasGroup.interactable = false;

            _outcomeBackdrop = overlayGo.AddComponent<Image>();
            _outcomeBackdrop.color = new Color(0.06f, 0.02f, 0.02f, 0.78f);
            _outcomeBackdrop.raycastTarget = false;
            RectTransform bgRt = _outcomeBackdrop.rectTransform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            GameObject stripGo = new GameObject("CenterStrip");
            stripGo.transform.SetParent(overlayGo.transform, false);
            Image stripImg = stripGo.AddComponent<Image>();
            stripImg.color = new Color(0.02f, 0.02f, 0.03f, 0.88f);
            stripImg.raycastTarget = false;
            RectTransform stripRt = stripImg.rectTransform;
            stripRt.anchorMin = new Vector2(0f, 0.38f);
            stripRt.anchorMax = new Vector2(1f, 0.62f);
            stripRt.offsetMin = Vector2.zero;
            stripRt.offsetMax = Vector2.zero;

            GameObject titleGo = new GameObject("OutcomeTitle");
            titleGo.transform.SetParent(stripGo.transform, false);
            _outcomeTitleText = titleGo.AddComponent<Text>();
            _outcomeTitleText.font = font;
            _outcomeTitleText.fontSize = 68;
            _outcomeTitleText.fontStyle = FontStyle.Bold;
            _outcomeTitleText.alignment = TextAnchor.MiddleCenter;
            Shadow titleShadow = titleGo.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 0f, 0f, 0.92f);
            titleShadow.effectDistance = new Vector2(3f, -3f);
            RectTransform titleRt = _outcomeTitleText.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0.32f);
            titleRt.anchorMax = new Vector2(1f, 0.95f);
            titleRt.offsetMin = new Vector2(24f, 0f);
            titleRt.offsetMax = new Vector2(-24f, 0f);

            GameObject subGo = new GameObject("OutcomeSubtitle");
            subGo.transform.SetParent(stripGo.transform, false);
            _outcomeSubtitleText = subGo.AddComponent<Text>();
            _outcomeSubtitleText.font = font;
            _outcomeSubtitleText.fontSize = 20;
            _outcomeSubtitleText.fontStyle = FontStyle.Bold;
            _outcomeSubtitleText.color = new Color(0.92f, 0.94f, 0.96f);
            _outcomeSubtitleText.alignment = TextAnchor.MiddleCenter;
            RectTransform subRt = _outcomeSubtitleText.rectTransform;
            subRt.anchorMin = new Vector2(0f, 0.06f);
            subRt.anchorMax = new Vector2(1f, 0.36f);
            subRt.offsetMin = new Vector2(24f, 0f);
            subRt.offsetMax = new Vector2(-24f, 0f);

            overlayGo.SetActive(false);
            _outcomeOverlayPanel = overlayGo;
        }

        private void EnsureBustMeter()
        {
            if (_bustMeterPanel != null) return;

            Font font = locationTimeText != null ? locationTimeText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject root = new GameObject("BustMeterPanel");
            root.transform.SetParent(transform, false);
            _bustMeterBorder = root.AddComponent<Image>();
            _bustMeterBorder.color = new Color(0.95f, 0.22f, 0.22f, 0.95f);
            _bustMeterBorder.raycastTarget = false;
            RectTransform rt = _bustMeterBorder.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.80f);
            rt.anchorMax = new Vector2(0.5f, 0.80f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(284f, 34f);

            GameObject bgGo = new GameObject("BustMeterBg");
            bgGo.transform.SetParent(root.transform, false);
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0.05f, 0.06f, 0.08f, 0.92f);
            bgImg.raycastTarget = false;
            RectTransform bgRt = bgImg.rectTransform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(2f, 2f);
            bgRt.offsetMax = new Vector2(-2f, -2f);

            GameObject fillGo = new GameObject("BustMeterFill");
            fillGo.transform.SetParent(bgGo.transform, false);
            _bustMeterFill = fillGo.AddComponent<Image>();
            _bustMeterFill.color = new Color(0.95f, 0.22f, 0.22f, 0.95f);
            _bustMeterFill.raycastTarget = false;
            RectTransform fillRt = _bustMeterFill.rectTransform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            GameObject txtGo = new GameObject("BustMeterLabel");
            txtGo.transform.SetParent(bgGo.transform, false);
            _bustMeterLabel = txtGo.AddComponent<Text>();
            _bustMeterLabel.font = font;
            _bustMeterLabel.fontSize = 13;
            _bustMeterLabel.fontStyle = FontStyle.Bold;
            _bustMeterLabel.color = Color.white;
            _bustMeterLabel.alignment = TextAnchor.MiddleCenter;
            _bustMeterLabel.text = "POLICE BUSTING YOU";
            Shadow sh = txtGo.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.9f);
            sh.effectDistance = new Vector2(1f, -1f);
            RectTransform txtRt = _bustMeterLabel.rectTransform;
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = Vector2.zero;
            txtRt.offsetMax = Vector2.zero;

            root.SetActive(false);
            _bustMeterPanel = root;
        }

        private static string ResolveKozhikodeNeighborhood(Vector3 worldPos)
        {
            if (worldPos.y < -10f)
            {
                return "INDOOR INTERIOR";
            }

            var (lat, lon) = KozhikodeGeoReference.UnityToLatLon(worldPos);
            if (lon >= 75.854) return "WESTERN GHATS / CHURAM PEAK";
            if (lon >= 75.840) return "KUNNAMANGALAM COUNTRYSIDE";
            if (lon >= 75.818 && lat >= 11.258 && lat < 11.280) return "KOVOOR / MEDICAL COLLEGE";
            if (lon >= 75.818) return "EASTERN COUNTRYSIDE";
            if (lat < 11.236 && lon < 75.795) return "BEYPORE PORT / PULIMUTTU";
            if (lat < 11.244) return "KALLAI RIVERFRONT & TIMBER YARDS";
            if (lon < 75.768 && lat >= 11.276) return "KAPPAD ROCKY COAST";
            if (lon < 75.768 && lat >= 11.264 && lat <= 11.276) return "VELLAYIL HARBOUR";
            if (lon < 75.772 && lat >= 11.253 && lat < 11.264) return "KOZHIKODE BEACH";
            if (lon < 75.776 && lat >= 11.244 && lat < 11.253) return "KUTTICHIRA / SOUTH BEACH";
            if (lon < 75.778 && lat >= 11.276) return "WEST HILL";
            if (lon >= 75.768 && lon < 75.782 && lat >= 11.264 && lat < 11.276) return "NADAKKAVU";
            if (lon >= 75.782 && lon < 75.802 && lat >= 11.264) return "ERANHIPALAM / SAROVARAM";
            if (lon >= 75.800 && lat >= 11.250 && lat < 11.272) return "THONDAYAD BYPASS / HILITE HUB";
            if (lon >= 75.7805 && lon <= 75.783 && lat >= 11.248 && lat <= 11.2535) return "SM STREET (MITTAYI THERUVU)";
            if (lon >= 75.776 && lon <= 75.782 && lat > 11.252 && lat <= 11.257) return "MANANCHIRA SQUARE";
            if (lon >= 75.777 && lon <= 75.786 && lat >= 11.244 && lat < 11.250) return "PALAYAM / RAILWAY STATION";
            if (lon >= 75.782 && lat >= 11.250 && lat < 11.264) return "MAVOOR ROAD / KSRTC";
            return "KOZHIKODE CITY";
        }
    }
}
