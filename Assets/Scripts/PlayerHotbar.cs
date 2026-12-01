using UnityEngine;
using UnityEngine.InputSystem;

public enum Tool { Sword, Hammer, Axe, Pickaxe, Bow, Staff, Blaster }

// Панель предметов внизу экрана: 1 — меч, 2 — молот, 3 — топор, 4 — кирка, 5 — лук, 6 — посох, 7 — бластер.
// Показывает в руке нужную модель.
// Сначала у героя только меч и лук. Остальное надо найти в мире (ToolPickup: E — взять).
// X — выбросить то, что в руке (если в руках не последняя вещь).
public class PlayerHotbar : MonoBehaviour
{
    public Transform swordModel;
    public Transform hammerModel;
    public Transform axeModel;
    public Transform pickaxeModel;
    public Transform bowModel;
    public Transform staffModel;
    public Transform blasterModel;

    static readonly string[] names = { "Меч", "Молот", "Топор", "Кирка", "Лук", "Посох", "Бластер" };

    public Tool Current { get; private set; } = Tool.Sword;

    // Что есть у героя (только у своего игрока)
    readonly bool[] owned = { true, false, false, false, true, false, false };
    public bool Has(Tool t) => owned[(int)t];

    void Start() { ShowTool(Current); }

    public void Give(Tool t, bool select = true)
    {
        bool had = owned[(int)t];
        owned[(int)t] = true;
        if (!had) StoryDirector.Toast("Новое: " + NameOf(t) + "  (клавиша " + ((int)t + 1) + ")");
        if (select) { Current = t; ShowTool(t); }
    }

    // Оставить только эти вещи (Глава 2: всё отобрали в плену)
    public void KeepOnly(params Tool[] keep)
    {
        for (int i = 0; i < owned.Length; i++) owned[i] = System.Array.IndexOf(keep, (Tool)i) >= 0;
        if (keep.Length > 0) { Current = keep[0]; ShowTool(Current); }
        else ShowTool((Tool)(-1));   // руки пустые (Глава 2: в темнице всё отобрали)
    }

    // Режим «Оборона»: всё сразу (кроме бластера — его ещё надо найти)
    public void GiveAllBasic()
    {
        for (int i = 0; i < owned.Length; i++) if ((Tool)i != Tool.Blaster) owned[i] = true;
    }

    void DropCurrent() => Drop(Current);

    // Взять в руку (из сумки)
    public void Equip(Tool t) => Select(t);

    public static string Describe(Tool t)
    {
        switch (t)
        {
            case Tool.Sword: return "Простой клинок с королевского склада. Мягкое железо, но рубит.";
            case Tool.Hammer: return "Молот строителя. Ставит и разбирает постройки, чинит стены.";
            case Tool.Axe: return "Топор. Рубит деревья, а в крайнем случае и тварей.";
            case Tool.Pickaxe: return "Кирка. Добывает камень и лайлилиум.";
            case Tool.Bow: return "Охотничий лук. Стрелы лежат в сумке.";
            case Tool.Staff: return "Посох с кристаллом лайлилиума. В нём живёт сила ядра.";
            default: return "Оружие чужаков из капсулы Арканы. Работает от энергоячейки.";
        }
    }

    public void Drop(Tool t)
    {
        if (!owned[(int)t]) return;
        int count = 0;
        foreach (bool b in owned) if (b) count++;
        if (count <= 1) { StoryDirector.Toast("Последнюю вещь не выбросить."); return; }
        if (PlayerCarry.Busy) return;
        owned[(int)t] = false;
        ToolPickup.Drop(t, transform.position + transform.forward * 0.9f + Vector3.up * 1.3f, transform.forward * 3f + Vector3.up * 2f);
        if (t == Current)
        {
            for (int i = 0; i < owned.Length; i++) if (owned[i]) { Current = (Tool)i; break; }
            ShowTool(Current);
        }
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.digit1Key.wasPressedThisFrame) Select(Tool.Sword);
        if (kb.digit2Key.wasPressedThisFrame) Select(Tool.Hammer);
        if (kb.digit3Key.wasPressedThisFrame) Select(Tool.Axe);
        if (kb.digit4Key.wasPressedThisFrame) Select(Tool.Pickaxe);
        if (kb.digit5Key.wasPressedThisFrame) Select(Tool.Bow);
        if (kb.digit6Key.wasPressedThisFrame) Select(Tool.Staff);
        if (kb.digit7Key.wasPressedThisFrame) Select(Tool.Blaster);
        if (kb.xKey.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked) DropCurrent();
    }

    void Select(Tool t)
    {
        if (!owned[(int)t]) return;   // этого ещё нет — надо найти
        Current = t; ShowTool(t);
    }

    public static string NameOf(Tool t) => names[(int)t];

    Transform ModelOf(Tool t)
    {
        switch (t)
        {
            case Tool.Sword: return swordModel;
            case Tool.Hammer: return hammerModel;
            case Tool.Axe: return axeModel;
            case Tool.Bow: return bowModel;
            case Tool.Staff: return staffModel;
            case Tool.Blaster: return blasterModel;
            default: return pickaxeModel;
        }
    }

    // Показать в руке нужный предмет (вызывается и для чужих игроков по сети)
    public void ShowTool(Tool t)
    {
        for (int i = 0; i < names.Length; i++)
        {
            Transform m = ModelOf((Tool)i);
            if (m != null) m.gameObject.SetActive((Tool)i == t);
        }
    }

    public Transform CurrentModel => ModelOf(Current);

    void OnGUI()
    {
        float w = 110, h = 46, gap = 8;
        int n = names.Length;
        float x = Screen.width / 2f - (w * n + gap * (n - 1)) / 2f;
        float y = Screen.height - h - 14;
        for (int i = 0; i < n; i++)
        {
            Rect r = new Rect(x + i * (w + gap), y, w, h);
            bool on = (int)Current == i;
            bool have = owned[i];
            Hud.Fill(r, on ? new Color(0.85f, 0.65f, 0.2f, 0.9f) : new Color(0f, 0f, 0f, have ? 0.55f : 0.25f), 6);
            GUI.Label(new Rect(r.x + 10, r.y + 3, 30, 20), (i + 1).ToString(), Hud.Tiny);
            if (have) GUI.Label(new Rect(r.x, r.y + 12, w, 30), names[i], Hud.Center);
        }
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            GUI.Label(new Rect(x, y - 20, 300, 20), "X — выбросить", Hud.Tiny);
        }
    }
}
