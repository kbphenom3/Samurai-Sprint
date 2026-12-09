using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Driver profiles: up to 5 aliases, each with its own records, garage, paint, credits and
    /// ghosts. LOAD switches profile, RESET wipes its progress, DELETE removes it. Reset and delete
    /// ask for a second press to confirm. NEW creates a profile from the typed alias.
    /// </summary>
    public class ProfileMenu : MonoBehaviour
    {
        [SerializeField] TMP_Text[] nameTexts = new TMP_Text[SaveSystem.MaxProfiles];
        [SerializeField] TMP_Text[] infoTexts = new TMP_Text[SaveSystem.MaxProfiles];
        [SerializeField] GameObject[] rows = new GameObject[SaveSystem.MaxProfiles];
        [SerializeField] Image[] rowBacks = new Image[SaveSystem.MaxProfiles];
        [SerializeField] TMP_InputField nameInput;
        [SerializeField] TMP_Text statusText;

        string pending;      // "reset:3" / "delete:3" waiting for a confirm press
        float pendingTime;

        void OnEnable() { pending = null; Refresh(""); }

        ProfileInfo At(int row)
        {
            var list = SaveSystem.Profiles.profiles;
            return row >= 0 && row < list.Count ? list[row] : null;
        }

        public void Select(int row)
        {
            var p = At(row);
            if (p == null) return;
            SaveSystem.SelectProfile(p.id);
            Sfx.Play("buy", 0.6f);
            Refresh($"Driving as {p.name}");
        }

        public void ResetRow(int row) => Confirm(row, "reset");
        public void DeleteRow(int row) => Confirm(row, "delete");

        void Confirm(int row, string action)
        {
            var p = At(row);
            if (p == null) return;
            string key = $"{action}:{p.id}";
            if (pending == key && Time.unscaledTime - pendingTime < 4f)
            {
                pending = null;
                if (action == "reset") { SaveSystem.ResetProfile(p.id); Refresh($"{p.name}: progress reset"); }
                else { SaveSystem.DeleteProfile(p.id); Refresh($"{p.name} deleted"); }
                Sfx.Play("fail", 0.5f);
                return;
            }
            pending = key;
            pendingTime = Time.unscaledTime;
            Sfx.Play("error", 0.6f);
            Refresh($"<color=#FF6A6A>Press {action.ToUpper()} again to confirm ({p.name})</color>");
        }

        public void Create()
        {
            string name = nameInput != null ? nameInput.text : "";
            if (string.IsNullOrWhiteSpace(name)) { Sfx.Play("error"); Refresh("Type an alias first"); return; }
            if (SaveSystem.Profiles.profiles.Count >= SaveSystem.MaxProfiles) { Sfx.Play("error"); Refresh("All 5 slots are taken - delete one first"); return; }
            var p = SaveSystem.CreateProfile(name);
            if (nameInput != null) nameInput.text = "";
            Sfx.Play("buy", 0.7f);
            Refresh(p != null ? $"Welcome, {p.name}" : "Could not create profile");
        }

        void Refresh(string status)
        {
            var list = SaveSystem.Profiles.profiles;
            for (int i = 0; i < SaveSystem.MaxProfiles; i++)
            {
                bool used = i < list.Count;
                if (i < rows.Length && rows[i] != null) rows[i].SetActive(used);
                if (!used) continue;
                var p = list[i];
                bool active = p.id == SaveSystem.Profiles.active;
                var d = SaveSystem.PeekProfile(p.id) ?? new SaveData();
                int stages = 0;
                if (d.owned != null) foreach (int o in d.owned) stages += o;
                if (d.garage != null) foreach (var c in d.garage) if (c.owned != null) foreach (int o in c.owned) stages += o;
                if (i < nameTexts.Length && nameTexts[i] != null)
                    nameTexts[i].text = active ? $"<color=#FFD54A>{p.name}</color>  <size=60%>ACTIVE</size>" : p.name;
                if (i < infoTexts.Length && infoTexts[i] != null)
                    infoTexts[i].text = $"Credits {d.credits:N0}   High score {d.championshipHighScore:N0}   Parts {stages}/{32 * CarCatalog.Count}";
                if (i < rowBacks.Length && rowBacks[i] != null)
                    rowBacks[i].color = active ? new Color(0.35f, 0.25f, 0.05f, 0.9f) : new Color(0.08f, 0.08f, 0.14f, 0.9f);
            }
            if (statusText != null) statusText.text = status;
        }
    }
}
