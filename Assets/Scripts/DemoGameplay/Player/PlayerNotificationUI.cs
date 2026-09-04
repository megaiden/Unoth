using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

namespace Unoth.DemoGameplay.Player
{
    [DisallowMultipleComponent]
    public class PlayerNotificationUI : MonoBehaviour
    {
        [Min(0.25f)] [SerializeField] private float messageDuration = 2.4f;
        [Min(0.01f)] [SerializeField] private float fadeInDuration = 0.12f;
        [Min(0.01f)] [SerializeField] private float fadeOutDuration = 0.28f;
        [SerializeField] private Text messageText;
        [SerializeField] private CanvasGroup messageGroup;

        private Coroutine presentationCoroutine;
        private PhotonView ownerView;

        private bool IsLocalPlayer =>
            !PhotonNetwork.InRoom || ownerView == null || ownerView.IsMine;

        private void Awake()
        {
            ownerView = GetComponent<PhotonView>();
            EnsurePresentation();
            SetVisible(false);
        }

        public void Show(string message)
        {
            if (!IsLocalPlayer || string.IsNullOrWhiteSpace(message))
                return;

            EnsurePresentation();
            if (messageText == null || messageGroup == null)
                return;

            messageText.text = message;
            if (presentationCoroutine != null)
                StopCoroutine(presentationCoroutine);
            presentationCoroutine = StartCoroutine(PresentMessage());
        }

        private IEnumerator PresentMessage()
        {
            messageGroup.gameObject.SetActive(true);
            yield return FadeTo(1f, fadeInDuration);
            yield return new WaitForSecondsRealtime(messageDuration);
            yield return FadeTo(0f, fadeOutDuration);
            messageGroup.gameObject.SetActive(false);
            presentationCoroutine = null;
        }

        private IEnumerator FadeTo(float targetAlpha, float duration)
        {
            float startAlpha = messageGroup.alpha;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                messageGroup.alpha = Mathf.Lerp(
                    startAlpha,
                    targetAlpha,
                    Mathf.Clamp01(elapsed / duration)
                );
                yield return null;
            }
            messageGroup.alpha = targetAlpha;
        }

        private void SetVisible(bool visible)
        {
            if (messageGroup == null)
                return;
            messageGroup.alpha = visible ? 1f : 0f;
            messageGroup.gameObject.SetActive(visible);
        }

        private void EnsurePresentation()
        {
            if (messageText != null && messageGroup == null)
                messageGroup = messageText.GetComponentInParent<CanvasGroup>();
            if (messageText != null && messageGroup != null)
                return;

            Canvas canvas = GetComponentInChildren<Canvas>(true);
            if (canvas == null)
                return;

            Transform existing = canvas.transform.Find("AdventureNotification");
            GameObject panelObject;
            if (existing != null)
            {
                panelObject = existing.gameObject;
            }
            else
            {
                panelObject = new GameObject(
                    "AdventureNotification",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Image),
                    typeof(CanvasGroup)
                );
                panelObject.transform.SetParent(canvas.transform, false);
            }

            RectTransform panelRect = panelObject.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0f);
            panelRect.anchorMax = new Vector2(0.5f, 0f);
            panelRect.pivot = new Vector2(0.5f, 0f);
            panelRect.anchoredPosition = new Vector2(0f, 62f);
            panelRect.sizeDelta = new Vector2(620f, 54f);
            panelRect.localScale = Vector3.one;

            Image background = panelObject.GetComponent<Image>();
            background.color = new Color(0.03f, 0.025f, 0.02f, 0.78f);
            background.raycastTarget = false;
            messageGroup = panelObject.GetComponent<CanvasGroup>();
            messageGroup.interactable = false;
            messageGroup.blocksRaycasts = false;

            if (messageText == null)
            {
                Transform existingText = panelObject.transform.Find("Message");
                GameObject textObject = existingText != null
                    ? existingText.gameObject
                    : new GameObject(
                        "Message",
                        typeof(RectTransform),
                        typeof(CanvasRenderer),
                        typeof(Text),
                        typeof(Outline)
                    );
                textObject.transform.SetParent(panelObject.transform, false);
                RectTransform textRect = textObject.GetComponent<RectTransform>();
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(18f, 5f);
                textRect.offsetMax = new Vector2(-18f, -5f);
                textRect.localScale = Vector3.one;

                messageText = textObject.GetComponent<Text>();
                messageText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                messageText.fontSize = 22;
                messageText.alignment = TextAnchor.MiddleCenter;
                messageText.color = new Color(1f, 0.93f, 0.72f, 1f);
                messageText.raycastTarget = false;

                Outline outline = textObject.GetComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
                outline.effectDistance = new Vector2(1f, -1f);
            }

            panelObject.transform.SetAsLastSibling();
        }
    }
}
