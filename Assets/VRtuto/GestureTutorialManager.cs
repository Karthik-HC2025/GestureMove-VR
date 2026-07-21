using UnityEngine;
using UnityEngine.UI;
using System.IO;
using TMPro;

namespace UnityEngine.XR.Hands.Samples.GestureSample
{
    /// <summary>
    /// Component attached directly to CoachingCardRoot to populate gesture tutorial cards 
    /// with images and text in their original scene position.
    /// Configures StepManager to loop through all 6 cards (Card 1 -> Card 2 -> Card 3 -> Card 4 -> Card 5 -> Card 6 -> Card 1).
    /// </summary>
    [ExecuteAlways]
    public class GestureTutorialManager : MonoBehaviour
    {
        private bool m_IsPopulated = false;

        // Cached 2D Sprites & Textures
        private Sprite m_TeleportDualSprite;
        private Texture2D m_TeleportDualTex;

        private Sprite m_WalkDualSprite;
        private Texture2D m_WalkDualTex;

        private Sprite m_TurnLeftDualSprite;
        private Texture2D m_TurnLeftDualTex;

        private Sprite m_TurnRightDualSprite;
        private Texture2D m_TurnRightDualTex;

        void OnEnable()
        {
            UpdateCoachingCardInPlace();
            EnsureStepManagerConfigured();
        }

        void Start()
        {
            UpdateCoachingCardInPlace();
            EnsureStepManagerConfigured();
        }

        void OnValidate()
        {
            UpdateCoachingCardInPlace();
            EnsureStepManagerConfigured();
        }

        public void EnsureStepManagerConfigured()
        {
            var stepManager = GetComponent<Unity.VRTemplate.StepManager>();
            if (stepManager == null) stepManager = GetComponentInParent<Unity.VRTemplate.StepManager>();
            if (stepManager == null) return;

            Transform card1 = transform.Find("Card 1");
            Transform card2 = transform.Find("Card 2");
            Transform card3 = transform.Find("Card 3");
            Transform card4 = transform.Find("Card 4");
            Transform card5 = transform.Find("Card 5");
            Transform card6 = transform.Find("Card 6");

            Transform[] cardTransforms = new Transform[] { card1, card2, card3, card4, card5, card6 };

            if (stepManager.m_StepList == null)
            {
                stepManager.m_StepList = new System.Collections.Generic.List<Unity.VRTemplate.StepManager.Step>();
            }

            stepManager.m_StepList.Clear();

            for (int i = 0; i < cardTransforms.Length; i++)
            {
                if (cardTransforms[i] != null)
                {
                    var step = new Unity.VRTemplate.StepManager.Step
                    {
                        stepObject = cardTransforms[i].gameObject,
                        buttonText = "Continue"
                    };
                    stepManager.m_StepList.Add(step);
                }
            }
        }

        public void UpdateCoachingCardInPlace()
        {
            LoadGestureVisuals();

            Transform card1 = transform.Find("Card 1");
            Transform card2 = transform.Find("Card 2");
            Transform card3 = transform.Find("Card 3");
            Transform card4 = transform.Find("Card 4");
            Transform card5 = transform.Find("Card 5");
            Transform card6 = transform.Find("Card 6");
            Transform card7 = transform.Find("Card 7");

            if (card1 != null) ConfigureCard(card1.gameObject, null, null, "Welcome to VR Gesture Move!", "Let's learn how to travel around the virtual space using simple hand gestures.");
            if (card2 != null) ConfigureCard(card2.gameObject, m_TeleportDualSprite, m_TeleportDualTex, "Gesture: Teleport", "Pinch your index finger to activate the teleport ray. Pinch again to teleport.");
            if (card3 != null) ConfigureCard(card3.gameObject, m_WalkDualSprite, m_WalkDualTex, "Gesture: Continuous Walk", "Pinch and hold your index finger to walk continuously in the direction you look.");
            if (card4 != null) ConfigureCard(card4.gameObject, m_TurnLeftDualSprite, m_TurnLeftDualTex, "Gesture: Snap Turn Left", "Bend your thumb inward (left) to turn Left.");
            if (card5 != null) ConfigureCard(card5.gameObject, m_TurnRightDualSprite, m_TurnRightDualTex, "Gesture: Snap Turn Right", "Extend your thumb outward / up (right) to turn Right.");
            if (card6 != null) ConfigureCard(card6.gameObject, m_TeleportDualSprite, m_TeleportDualTex, "You are Ready!", "You have mastered all locomotion gestures. Click Continue to repeat.");
            if (card7 != null) card7.gameObject.SetActive(false);

            m_IsPopulated = true;
        }

        private void ConfigureCard(GameObject cardObj, Sprite sprite, Texture2D tex, string titleText, string bodyText)
        {
            if (cardObj == null) return;

            var tmps = cardObj.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (tmps.Length >= 2)
            {
                tmps[0].text = titleText;
                tmps[1].text = bodyText;
                tmps[0].gameObject.SetActive(!string.IsNullOrEmpty(titleText));
                tmps[1].gameObject.SetActive(!string.IsNullOrEmpty(bodyText));

                for (int i = 2; i < tmps.Length; i++)
                {
                    if (tmps[i].gameObject.activeSelf)
                    {
                        tmps[i].text = "";
                        tmps[i].gameObject.SetActive(false);
                    }
                }
            }
            else if (tmps.Length == 1)
            {
                string combinedText = titleText + (string.IsNullOrEmpty(bodyText) ? "" : "\n\n" + bodyText);
                tmps[0].text = combinedText;
                tmps[0].gameObject.SetActive(true);
            }

            if (sprite != null)
            {
                var images = cardObj.GetComponentsInChildren<Image>(true);
                foreach (var img in images)
                {
                    string nameLower = img.gameObject.name.ToLower();
                    if (nameLower.Contains("background") || nameLower.Contains("panel") || nameLower.Contains("outline") || nameLower.Contains("border") || nameLower.Contains("mask"))
                        continue;

                    img.sprite = sprite;
                    img.gameObject.SetActive(true);
                    break;
                }
            }

            if (tex != null)
            {
                var rawImages = cardObj.GetComponentsInChildren<RawImage>(true);
                foreach (var rawImg in rawImages)
                {
                    string nameLower = rawImg.gameObject.name.ToLower();
                    if (nameLower.Contains("background") || nameLower.Contains("panel") || nameLower.Contains("mask"))
                        continue;

                    rawImg.texture = tex;
                    rawImg.gameObject.SetActive(true);
                    break;
                }
            }
        }

        private void LoadGestureVisuals()
        {
            string dir = "C:\\Users\\Karthik H C\\.gemini\\antigravity-ide\\brain\\faf5a4a2-caef-4966-a726-6f3baa2304b6";
            if (!Directory.Exists(dir)) return;

            string card2_photo1 = Path.Combine(dir, "media__1784443178053.png");
            string card2_photo2 = Path.Combine(dir, "media__1784443329827.png");
            if (m_TeleportDualSprite == null) m_TeleportDualSprite = CreateSideBySideSpriteWithArrow(card2_photo1, card2_photo2, out m_TeleportDualTex);

            string card3_photo1 = Path.Combine(dir, "media__1784443348066.jpg");
            string card3_photo2 = Path.Combine(dir, "media__1784443354909.jpg");
            if (m_WalkDualSprite == null) m_WalkDualSprite = CreateSideBySideSpriteWithArrow(card3_photo1, card3_photo2, out m_WalkDualTex);

            string card4_photo1 = Path.Combine(dir, "media__1784443479807.jpg");
            string card4_photo2 = Path.Combine(dir, "media__1784443484999.jpg");
            if (m_TurnLeftDualSprite == null) m_TurnLeftDualSprite = CreateSideBySideSpriteWithArrow(card4_photo1, card4_photo2, out m_TurnLeftDualTex);

            string card5_photo1 = Path.Combine(dir, "media__1784443545729.jpg");
            string card5_photo2 = Path.Combine(dir, "media__1784443551532.jpg");
            if (m_TurnRightDualSprite == null) m_TurnRightDualSprite = CreateSideBySideSpriteWithArrow(card5_photo1, card5_photo2, out m_TurnRightDualTex);
        }

        private Sprite CreateSideBySideSpriteWithArrow(string path1, string path2, out Texture2D combinedTex)
        {
            combinedTex = null;
            if (!File.Exists(path1) || !File.Exists(path2)) return null;

            try
            {
                byte[] b1 = File.ReadAllBytes(path1);
                byte[] b2 = File.ReadAllBytes(path2);

                Texture2D t1 = new Texture2D(2, 2);
                Texture2D t2 = new Texture2D(2, 2);

                if (!t1.LoadImage(b1) || !t2.LoadImage(b2)) return null;

                int h = Mathf.Min(t1.height, t2.height);
                int w1 = Mathf.RoundToInt((float)t1.width / t1.height * h);
                int w2 = Mathf.RoundToInt((float)t2.width / t2.height * h);
                int gapWidth = 40;

                Texture2D combined = new Texture2D(w1 + gapWidth + w2, h, TextureFormat.RGBA32, false);
                Color darkBg = new Color(0.07f, 0.07f, 0.09f, 1f);

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w1; x++)
                    {
                        float u = (float)x / w1;
                        float v = (float)y / h;
                        combined.SetPixel(x, y, t1.GetPixelBilinear(u, v));
                    }
                }

                for (int y = 0; y < h; y++)
                {
                    for (int x = w1; x < w1 + gapWidth; x++)
                    {
                        combined.SetPixel(x, y, darkBg);
                    }
                }

                DrawArrow(combined, w1 + 8, h / 2, gapWidth - 16, new Color(0f, 0.75f, 1f, 1f));

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w2; x++)
                    {
                        float u = (float)x / w2;
                        float v = (float)y / h;
                        combined.SetPixel(w1 + gapWidth + x, y, t2.GetPixelBilinear(u, v));
                    }
                }

                combined.Apply();
                combinedTex = combined;
                return Sprite.Create(combined, new Rect(0, 0, combined.width, combined.height), new Vector2(0.5f, 0.5f));
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[GestureTutorialManager] Error stitching photos with arrow: {ex.Message}");
                return null;
            }
        }

        private void DrawArrow(Texture2D tex, int startX, int startY, int arrowWidth, Color color)
        {
            int endX = startX + arrowWidth;
            int thickness = 4;

            for (int x = startX; x <= endX; x++)
            {
                for (int ty = -thickness / 2; ty <= thickness / 2; ty++)
                {
                    int py = startY + ty;
                    if (x >= 0 && x < tex.width && py >= 0 && py < tex.height)
                    {
                        tex.SetPixel(x, py, color);
                    }
                }
            }

            int headSize = 10;
            for (int i = 0; i <= headSize; i++)
            {
                int ax = endX - i;
                int ayUpper = startY + i;
                int ayLower = startY - i;

                for (int tx = -thickness / 2; tx <= thickness / 2; tx++)
                {
                    int px = ax + tx;
                    if (px >= 0 && px < tex.width)
                    {
                        if (ayUpper >= 0 && ayUpper < tex.height) tex.SetPixel(px, ayUpper, color);
                        if (ayLower >= 0 && ayLower < tex.height) tex.SetPixel(px, ayLower, color);
                    }
                }
            }
        }
    }
}
