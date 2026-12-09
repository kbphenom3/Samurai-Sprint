using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace Racing
{
    /// <summary>
    /// The race leaderboard: position, driver (rivals by name, with the car they drive) and either
    /// their finishing time or the gap to you. Shown live on the HUD during a race with rivals, and as
    /// the final classification on the results screen.
    /// </summary>
    public class Standings : MonoBehaviour
    {
        TextMeshProUGUI text;
        float timer;

        /// <summary>One formatted line per racer, in race order.</summary>
        public static List<string> Build(RaceController race, bool final)
        {
            var lines = new List<string>();
            var cm = race != null ? race.Checkpoints : null;
            if (cm == null || race.Player == null) return lines;
            float pm = cm.RoadMeters(race.Player);
            float pSpeed = race.Player.TryGetComponent(out Rigidbody prb) ? prb.linearVelocity.magnitude : 0f;
            float pFinish = cm.FinishTime(race.Player);
            int pos = 0;
            foreach (var r in cm.Ranking)
            {
                pos++;
                bool me = r.isPlayer;
                string car = "";
                if (!me && r.TryGetComponent(out RivalBody body))
                {
                    int ci = CarCatalog.IndexOf(body.CarId);
                    if (ci >= 0) car = $" <size=70%><color=#9A9AB0>{CarCatalog.Names[ci]}</color></size>";
                }
                string name = me ? "<color=#FFD54A>YOU</color>" : (r.displayName ?? r.name);
                float ft = cm.FinishTime(r);
                string tail;
                if (ft > 0f)
                {
                    tail = pFinish > 0f && !me ? $"{TimeFormat.Format(ft)} <size=70%>({Signed(ft - pFinish)})</size>" : TimeFormat.Format(ft);
                }
                else if (me) tail = final ? "<color=#FF6A6A>DNF</color>" : "";
                else
                {
                    // still running: gap to you along the road, in seconds at the slower car's speed
                    float gapM = cm.RoadMeters(r) - pm;   // > 0: they're ahead
                    float v = Mathf.Max(12f, r.TryGetComponent(out AIRacer ai) ? Mathf.Min(ai.Speed, Mathf.Max(pSpeed, 12f)) : pSpeed);
                    float s = gapM / v;
                    tail = final && pFinish > 0f ? $"<size=70%>~{Signed(-s)} (running)</size>"
                         : $"<color={(s > 0f ? "#FF7A7A" : "#7CFF9A")}>{Signed(-s)}</color>";
                }
                string row = $"<color=#FFD54A>{pos}</color>  {name}{car}  {tail}";
                lines.Add(me ? $"<b>{row}</b>" : row);
            }
            return lines;
        }

        static string Signed(float seconds) => (seconds >= 0f ? "+" : "-") + Mathf.Abs(seconds).ToString("0.0") + "s";

        // ------------------------------------------------------------------ live HUD board

        /// <summary>Adds the live board to the HUD canvas (top-left, under the position panel).</summary>
        public static void AttachTo(Canvas canvas)
        {
            if (canvas == null || canvas.GetComponentInChildren<Standings>(true) != null) return;
            var go = new GameObject("Standings", typeof(RectTransform));
            go.transform.SetParent(canvas.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(30f, -380f); rt.sizeDelta = new Vector2(520f, 260f);
            var st = go.AddComponent<Standings>();
            st.text = go.AddComponent<TextMeshProUGUI>();
            var any = canvas.GetComponentInChildren<TextMeshProUGUI>(true);
            if (any != null && any != st.text) { st.text.font = any.font; st.text.fontSharedMaterial = any.fontSharedMaterial; }
            st.text.fontSize = 24; st.text.richText = true; st.text.raycastTarget = false;
            st.text.alignment = TextAlignmentOptions.TopLeft;
            st.text.lineSpacing = 6f;
            st.text.outlineWidth = 0.2f; st.text.outlineColor = new Color32(0, 0, 0, 200);
        }

        void Update()
        {
            var race = RaceController.Current;
            bool show = race != null && race.RacerCount > 1 &&
                        (race.State == RaceState.Racing || race.State == RaceState.Finished);
            if (text.enabled != show) text.enabled = show;
            if (!show) return;
            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;
            timer = 0.25f;
            var sb = new StringBuilder();
            foreach (var l in Build(race, false)) sb.AppendLine(l);
            text.text = sb.ToString();
        }
    }
}
