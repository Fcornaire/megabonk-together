using MegabonkTogether.Common;
using MegabonkTogether.Scripts.Button;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;

namespace MegabonkTogether.Scripts.Modal
{
    internal class UpdateAvailableModal : ModalBase
    {
#if NEXUS
        private const string UPDATE_SOURCE = "the Nexus Mods website";
#elif GAMEBANANA
        private const string UPDATE_SOURCE = "the GameBanana website";
#else
        private const string UPDATE_SOURCE = "Thunderstore mod manager or Github if SteamDeck/Proton";
#endif

        private CustomButton updateButton;
        private CustomButton closeButton;
        private readonly IAutoUpdaterService autoUpdaterService = Plugin.Services.GetService<IAutoUpdaterService>();

        public static bool IsOpen { get; private set; }

        protected override Vector2 PanelSize => autoUpdaterService.IsCustomBuild() ? new(500, 300) : new(700, 420);

        protected override void OnUICreated()
        {
            foreach (var button in WindowManager.activeWindow.allButtons)
            {
                button.SetInteractable(false);
            }

            CreateVersionText();

            if (!autoUpdaterService.IsCustomBuild())
            {
                CreateUpdateButton();
            }

            CreateCloseButton();
            IsOpen = closeButton != null;
        }

        protected void Update()
        {
            if (updateButton != null)
            {
                updateButton.SetInteractable(true);
            }

            if (closeButton != null)
            {
                closeButton.SetInteractable(true);
            }
        }

        private void CreateVersionText()
        {
            var isCustomBuild = autoUpdaterService.IsCustomBuild();
            var textObj = new GameObject("VersionText");
            textObj.transform.SetParent(panel.transform, false);

            var rectTransform = textObj.AddComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.5f, isCustomBuild ? 0.6f : 0.63f);
            rectTransform.anchorMax = rectTransform.anchorMin;
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = Vector2.zero;
            rectTransform.sizeDelta = isCustomBuild ? new Vector2(450, 120) : new Vector2(640, 260);

            var text = textObj.AddComponent<TextMeshProUGUI>();
            if (isCustomBuild)
            {
                text.text = $"Megabonk together Version {autoUpdaterService.GetDownloadedVersion()}\nis available!\nPlease update through {UPDATE_SOURCE}.";
            }
            else
            {
                text.text = $"Megabonk together Version {autoUpdaterService.GetDownloadedVersion()} is ready!\nUpdate now, or close this and it will be applied at game quit.\nTOGETHER! is not available until then.\n\n<size=22>If this message comes back, download the mod manually:\ngithub.com/Fcornaire/megabonk-together/releases/latest</size>";
            }
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = isCustomBuild ? 30 : 28;
            text.color = Color.white;
        }

        private void CreateCloseButton()
        {
            var mainMenu = Plugin.Instance.GetMainMenu();
            if (mainMenu == null)
            {
                Plugin.Log.LogError("MainMenu not found for close button!");
                return;
            }

            var buttonObj = GameObject.Instantiate(mainMenu.btnPlay.gameObject);
            buttonObj.transform.SetParent(panel.transform, false);

            var originalButton = buttonObj.GetComponent<MyButtonNormal>();
            if (originalButton != null)
            {
                UnityEngine.Object.DestroyImmediate(originalButton);
            }

            UnityEngine.UI.Button button = buttonObj.GetComponentInChildren<UnityEngine.UI.Button>();
            if (button != null)
            {
                button.onClick = new();
            }

            closeButton = buttonObj.AddComponent<CustomButton>();
            closeButton.SetOnClickAction(OnCloseClicked);

            var textWrapper = buttonObj.GetComponent<ButtonTextWrapper>();
            textWrapper.t_text.text = "Close";
            textWrapper.t_text.fontSize = 32;

            var rectTransform = buttonObj.GetComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(autoUpdaterService.IsCustomBuild() ? 0.5f : 0.78f, 0.15f);
            rectTransform.anchorMax = rectTransform.anchorMin;
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = new Vector2(0, 0);
            rectTransform.sizeDelta = new Vector2(200, 50);
        }

        private void CreateUpdateButton()
        {
            var mainMenu = Plugin.Instance.GetMainMenu();
            if (mainMenu == null)
            {
                Plugin.Log.LogError("MainMenu not found for update button!");
                return;
            }

            var buttonObj = GameObject.Instantiate(mainMenu.btnPlay.gameObject);
            buttonObj.transform.SetParent(panel.transform, false);

            var originalButton = buttonObj.GetComponent<MyButtonNormal>();
            if (originalButton != null)
            {
                UnityEngine.Object.DestroyImmediate(originalButton);
            }

            UnityEngine.UI.Button button = buttonObj.GetComponentInChildren<UnityEngine.UI.Button>();
            if (button != null)
            {
                button.onClick = new();
            }

            updateButton = buttonObj.AddComponent<CustomButton>();
            updateButton.SetOnClickAction(OnUpdateClicked);

            var textWrapper = buttonObj.GetComponent<ButtonTextWrapper>();
            textWrapper.t_text.text = "Quit & Update";
            textWrapper.t_text.fontSize = 36;

            var rectTransform = buttonObj.GetComponent<RectTransform>();
            rectTransform.anchorMin = new Vector2(0.35f, 0.15f);
            rectTransform.anchorMax = rectTransform.anchorMin;
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = Vector2.zero;
            rectTransform.sizeDelta = new Vector2(300, 70);
        }

        private void OnCloseClicked()
        {
            AudioManager.Instance?.PlaySfx(AudioManager.Instance.uiSelect.sounds[0]);
            CloseModal();

            foreach (var button in WindowManager.activeWindow.allButtons)
            {
                button.SetInteractable(true);
            }
        }

        private void OnUpdateClicked()
        {
            AudioManager.Instance.PlaySfx(AudioManager.Instance.uiSelect.sounds[0]);

            if (autoUpdaterService.IsCustomBuild())
            {
                return;
            }

            Application.Quit();
        }

        public override void OnDestroy()
        {
            IsOpen = false;
            base.OnDestroy();
        }
    }
}
