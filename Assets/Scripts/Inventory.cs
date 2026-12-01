using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Инвентарь игрока: ресурсы (брёвна, камень, доски, блоки, лайлилиум) и детали «в руках».
//   I — открыть сумку.
// Ресурсы, которые лежат рядом, сами прилетают в сумку, справа всплывает «+2 Бревно».
public class Inventory : MonoBehaviour
{
    public int startLogs = 10;      // с чем высаживаемся с дирижабля
    public int startArrows = 20;
    public float pickupRadius = 3f;

    readonly Dictionary<ResourceType, int> res = new Dictionary<ResourceType, int>();
    readonly Dictionary<string, int> pieces = new Dictionary<string, int>();
    readonly Dictionary<string, string> pieceNames = new Dictionary<string, string>();

    // Всплывающие «+N ресурс»
    class Note { public ResourceType type; public int amount; public float time; }
    readonly List<Note> notes = new List<Note>();

    bool open;

    void Start()
    {
        Add(ResourceType.Wood, startLogs, false);
        Add(ResourceType.Arrow, startArrows, false);
    }

    // ---------- ресурсы ----------
    public int Count(ResourceType t) => res.TryGetValue(t, out int n) ? n : 0;

    public void Add(ResourceType t, int amount, bool notify = true)
    {
        if (amount == 0) return;
        res[t] = Mathf.Max(0, Count(t) + amount);
        if (!notify || amount < 0) return;
        Note last = notes.Count > 0 ? notes[notes.Count - 1] : null;
        if (last != null && last.type == t && Time.time - last.time < 1.5f) { last.amount += amount; last.time = Time.time; }
        else notes.Add(new Note { type = t, amount = amount, time = Time.time });
        if (notes.Count > 6) notes.RemoveAt(0);
    }

    public bool Has(ResourceType t, int amount) => Count(t) >= amount;

    public bool Take(ResourceType t, int amount)
    {
        if (!Has(t, amount)) return false;
        res[t] = Count(t) - amount;
        return true;
    }

    public bool CanAfford(BuildPiece p)
    {
        for (int i = 0; i < p.costTypes.Length && i < p.costAmounts.Length; i++)
            if (Count(p.costTypes[i]) < p.costAmounts[i]) return false;
        return true;
    }

    public bool Spend(BuildPiece p)
    {
        if (!CanAfford(p)) return false;
        for (int i = 0; i < p.costTypes.Length && i < p.costAmounts.Length; i++)
            res[p.costTypes[i]] = Count(p.costTypes[i]) - p.costAmounts[i];
        return true;
    }

    // Короткая строка для HUD: «Бревно 10 · Доски 4»
    public string Summary()
    {
        string s = "";
        foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType)))
        {
            int n = Count(t);
            if (n > 0) s += (s.Length > 0 ? "   ·   " : "") + ResourcePickup.Name(t) + " " + n;
        }
        return s.Length > 0 ? s : "Сумка пуста";
    }

    // При смерти: половина каждого ресурса выпадает на землю. true — если что-то выпало
    public bool DropHalf(Vector3 position)
    {
        bool any = false;
        foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType)))
        {
            int drop = Count(t) / 2;
            if (drop <= 0) continue;
            res[t] = Count(t) - drop;
            ResourcePickup.Spawn(t, drop, position);
            any = true;
        }
        return any;
    }

    // ---------- детали в руках ----------
    public int PieceCount(string id) => id != null && pieces.TryGetValue(id, out int n) ? n : 0;

    public void AddPiece(string id, string displayName = null)
    {
        if (string.IsNullOrEmpty(id)) return;
        pieces[id] = PieceCount(id) + 1;
        if (displayName != null) pieceNames[id] = displayName;
    }

    public bool TakePiece(string id)
    {
        int n = PieceCount(id);
        if (n <= 0) return false;
        pieces[id] = n - 1;
        return true;
    }

    // ---------- сбор ----------
    void Update()
    {
        Vector3 me = transform.position;
        for (int i = ResourcePickup.All.Count - 1; i >= 0; i--)
        {
            ResourcePickup p = ResourcePickup.All[i];
            if (!p.CanCollect) continue;
            float d = Vector3.Distance(p.transform.position, me);
            if (d > pickupRadius) continue;
            if (d < 0.9f)
            {
                Add(p.type, p.amount, true);
                Destroy(p.gameObject);
                continue;
            }
            Rigidbody rb = p.GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;
            p.transform.position = Vector3.MoveTowards(p.transform.position, me, 10f * Time.deltaTime);
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.iKey.wasPressedThisFrame)
        {
            if (open) Close(true);
            else if (Panels.Open("inventory")) open = true;
        }
        if (open && kb.escapeKey.wasPressedThisFrame) Close(false);
        if (open && !Panels.Is("inventory")) open = false;
    }

    void Close(bool relock)
    {
        open = false;
        Panels.Close("inventory", relock);
    }

    void OnDisable() { if (open) Close(false); }

    // ---------- экран ----------
    void OnGUI()
    {
        // Всплывашки справа: «+2 Бревно»
        float y = Screen.height * 0.35f;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            Note n = notes[i];
            float age = Time.time - n.time;
            if (age > 3f) { if (Event.current.type == EventType.Repaint) notes.RemoveAt(i); continue; }
            float a = Mathf.Clamp01(3f - age);
            Rect r = new Rect(Screen.width - 230, y, 210, 30);
            Hud.Fill(r, new Color(0f, 0f, 0f, 0.55f * a), 8);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            ResIcon(new Rect(r.x + 6, r.y + 4, 22, 22), n.type, true);
            GUI.Label(new Rect(r.x + 34, r.y + 3, 180, 24), "+" + n.amount + "  " + ResourcePickup.Name(n.type), Hud.Small);
            GUI.color = old;
            y += 36;
        }
        if (open) DrawPanel();
        else if (Cursor.lockState == CursorLockMode.Locked)
            GUI.Label(new Rect(Screen.width / 2f + 420, Screen.height - 40, 200, 20), "I — сумка", Hud.Tiny);
    }

    // ---------- сумка: снаряжение, ячейки, карточка предмета ----------
    int selKind = -1;           // 0 — вещь с пояса, 1 — ресурс, 2 — деталь
    int selIndex;
    string selPiece;
    PlayerHotbar hotbar;

    static readonly Tool[] AllTools = { Tool.Sword, Tool.Hammer, Tool.Axe, Tool.Pickaxe, Tool.Bow, Tool.Staff, Tool.Blaster };

    static string ResDescribe(ResourceType t)
    {
        switch (t)
        {
            case ResourceType.Wood: return "Бревно. Из него делают частокол, а на верстаке — доски.";
            case ResourceType.Stone: return "Камень. У каменотёса из него тешут блоки.";
            case ResourceType.Plank: return "Доски с верстака. Для стен, полов и крыш.";
            case ResourceType.StoneBlock: return "Тёсаный каменный блок. Самые крепкие стены.";
            case ResourceType.Arrow: return "Стрелы для лука. Подобранные стрелы снова попадают сюда.";
            default: return "Лайлилиум — кристалл, в котором живёт сила ядра. Светится в темноте.";
        }
    }

    void DrawPanel()
    {
        if (hotbar == null) hotbar = GetComponent<PlayerHotbar>();
        Event ev = Event.current;
        float W = Mathf.Min(900f, Screen.width - 40f), H = Mathf.Min(580f, Screen.height - 40f);
        Rect panel = new Rect((Screen.width - W) / 2f, (Screen.height - H) / 2f, W, H);
        Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.35f));
        Hud.Fill(panel, new Color(0.1f, 0.085f, 0.07f, 0.97f), 14);
        Hud.Fill(new Rect(panel.x, panel.y, W, 4), new Color(0.9f, 0.65f, 0.3f, 0.9f), 2);
        GUI.Label(new Rect(panel.x + 24, panel.y + 14, 300, 30), "Сумка", Hud.Big);

        float leftW = W * 0.6f;
        float slot = Mathf.Min(78f, (leftW - 48f - 6 * 8f) / 7f);
        float x0 = panel.x + 24, yy = panel.y + 58;

        // --- пояс (то, что на клавишах 1–7) ---
        GUI.Label(new Rect(x0, yy, 300, 20), "СНАРЯЖЕНИЕ  ·  клавиши 1–7", Hud.Tiny);
        yy += 22;
        for (int i = 0; i < AllTools.Length; i++)
        {
            Tool t = AllTools[i];
            bool have = hotbar != null && hotbar.Has(t);
            Rect r = new Rect(x0 + i * (slot + 8f), yy, slot, slot);
            bool sel = selKind == 0 && selIndex == i;
            bool cur = hotbar != null && hotbar.Current == t && have;
            Slot(r, have, sel, cur);
            if (have) ToolIcon(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 28), t);
            GUI.Label(new Rect(r.x + 5, r.y + 2, 20, 16), (i + 1).ToString(), Hud.Tiny);
            GUI.Label(new Rect(r.x, r.yMax - 20, r.width, 18), have ? PlayerHotbar.NameOf(t) : "—", Hud.CenterTiny);
            if (have && GUI.Button(r, GUIContent.none, GUIStyle.none)) { selKind = 0; selIndex = i; }
        }
        yy += slot + 22;

        // --- ячейки сумки ---
        GUI.Label(new Rect(x0, yy, 300, 20), "ВЕЩИ", Hud.Tiny);
        yy += 22;
        var items = new List<(int kind, int idx, string piece)>();
        foreach (ResourceType t in System.Enum.GetValues(typeof(ResourceType))) if (Count(t) > 0) items.Add((1, (int)t, null));
        foreach (var kv in pieces) if (kv.Value > 0) items.Add((2, 0, kv.Key));
        int cols = 6, rows = 4;
        float cell = Mathf.Min(slot * 1.05f, (leftW - 48f - (cols - 1) * 8f) / cols);
        for (int i = 0; i < cols * rows; i++)
        {
            Rect r = new Rect(x0 + (i % cols) * (cell + 8f), yy + (i / cols) * (cell + 8f), cell, cell);
            if (i >= items.Count) { Slot(r, false, false, false); continue; }
            var it = items[i];
            bool sel = selKind == it.kind && (it.kind == 1 ? selIndex == it.idx : selPiece == it.piece);
            Slot(r, true, sel, false);
            if (it.kind == 1)
            {
                ResourceType t = (ResourceType)it.idx;
                ResIcon(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 28), t, false);
                GUI.Label(new Rect(r.x, r.yMax - 20, r.width - 6, 18), Count(t).ToString(), new GUIStyle(Hud.Tiny) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold });
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { selKind = 1; selIndex = it.idx; }
            }
            else
            {
                Hud.Fill(new Rect(r.x + 14, r.y + 12, r.width - 28, r.height - 34), new Color(0.45f, 0.62f, 0.9f, 0.6f), 4);
                GUI.Label(new Rect(r.x, r.yMax - 20, r.width - 6, 18), "×" + PieceCount(it.piece), new GUIStyle(Hud.Tiny) { alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold });
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { selKind = 2; selPiece = it.piece; }
            }
        }

        // --- карточка выбранного предмета ---
        Rect card = new Rect(panel.x + leftW + 8f, panel.y + 58, W - leftW - 32f, H - 110);
        Hud.Fill(card, new Color(1f, 1f, 1f, 0.05f), 12);
        float cx = card.x + 18, cw = card.width - 36, cy = card.y + 16;
        GUIStyle wrap = new GUIStyle(Hud.Small) { wordWrap = true, normal = { textColor = new Color(0.9f, 0.88f, 0.82f) } };
        if (selKind == 0 && hotbar != null && hotbar.Has(AllTools[selIndex]))
        {
            Tool t = AllTools[selIndex];
            Rect ic = new Rect(cx + cw / 2f - 50, cy, 100, 100);
            Hud.Fill(ic, new Color(0f, 0f, 0f, 0.3f), 12);
            ToolIcon(new Rect(ic.x + 14, ic.y + 10, 72, 80), t);
            cy += 112;
            GUI.Label(new Rect(cx, cy, cw, 28), PlayerHotbar.NameOf(t), Hud.CenterBig);
            cy += 34;
            float th = wrap.CalcHeight(new GUIContent(PlayerHotbar.Describe(t)), cw);
            GUI.Label(new Rect(cx, cy, cw, th), PlayerHotbar.Describe(t), wrap);
            cy = card.yMax - 112;
            bool cur = hotbar.Current == t;
            if (Button(new Rect(cx, cy, cw, 44), cur ? "Уже в руке" : "Взять в руку", !cur)) hotbar.Equip(t);
            if (Button(new Rect(cx, cy + 52, cw, 44), "Выбросить", true)) { hotbar.Drop(t); selKind = -1; }
        }
        else if (selKind == 1 && Count((ResourceType)selIndex) > 0)
        {
            ResourceType t = (ResourceType)selIndex;
            Rect ic = new Rect(cx + cw / 2f - 50, cy, 100, 100);
            Hud.Fill(ic, new Color(0f, 0f, 0f, 0.3f), 12);
            ResIcon(new Rect(ic.x + 18, ic.y + 18, 64, 64), t, false);
            cy += 112;
            GUI.Label(new Rect(cx, cy, cw, 28), ResourcePickup.Name(t) + "  ×" + Count(t), Hud.CenterBig);
            cy += 34;
            float th = wrap.CalcHeight(new GUIContent(ResDescribe(t)), cw);
            GUI.Label(new Rect(cx, cy, cw, th), ResDescribe(t), wrap);
            cy = card.yMax - 112;
            Vector3 at = transform.position + transform.forward * 1.2f + Vector3.up * 1f;
            if (Button(new Rect(cx, cy, cw, 44), "Выбросить 1", true) && Take(t, 1)) ResourcePickup.SpawnDropped(t, 1, at);
            int all = Count(t);
            if (Button(new Rect(cx, cy + 52, cw, 44), "Выбросить все (" + all + ")", true) && Take(t, all)) { ResourcePickup.SpawnDropped(t, all, at); selKind = -1; }
        }
        else if (selKind == 2 && PieceCount(selPiece) > 0)
        {
            string nm = pieceNames.TryGetValue(selPiece, out string n2) ? n2 : selPiece;
            GUI.Label(new Rect(cx, cy + 20, cw, 28), nm + "  ×" + PieceCount(selPiece), Hud.CenterBig);
            GUI.Label(new Rect(cx, cy + 60, cw, 80), "Деталь постройки, снятая молотом (F). Поставить обратно можно молотом (2).", wrap);
        }
        else
        {
            selKind = -1;
            GUI.Label(new Rect(cx, card.y + card.height / 2f - 30, cw, 60), "Нажми на вещь,\nчтобы рассмотреть её", new GUIStyle(Hud.Center) { wordWrap = true, normal = { textColor = new Color(1f, 1f, 1f, 0.45f) } });
        }

        GUI.Label(new Rect(panel.x, panel.yMax - 34, W, 24), "I / Esc — закрыть", Hud.CenterTiny);
    }

    static void Slot(Rect r, bool filled, bool selected, bool current)
    {
        Color bg = selected ? new Color(0.95f, 0.7f, 0.3f, 0.35f) : filled ? new Color(1f, 1f, 1f, 0.09f) : new Color(1f, 1f, 1f, 0.03f);
        Hud.Fill(r, bg, 10);
        if (current) Hud.Fill(new Rect(r.x, r.yMax - 3, r.width, 3), new Color(0.95f, 0.7f, 0.3f), 2);
        if (r.Contains(Event.current.mousePosition) && filled) Hud.Fill(r, new Color(1f, 1f, 1f, 0.06f), 10);
    }

    static bool Button(Rect r, string text, bool enabled)
    {
        bool hover = enabled && r.Contains(Event.current.mousePosition);
        Hud.Fill(r, !enabled ? new Color(1f, 1f, 1f, 0.05f) : hover ? new Color(1f, 0.8f, 0.4f) : new Color(0.8f, 0.58f, 0.24f), 8);
        GUI.Label(r, text, new GUIStyle(Hud.Center) { normal = { textColor = enabled ? new Color(0.12f, 0.07f, 0.02f) : new Color(1f, 1f, 1f, 0.4f) } });
        return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // Картинка вещи из простых фигур
    static void ToolIcon(Rect r, Tool t)
    {
        Color wood = new Color(0.55f, 0.38f, 0.2f), iron = new Color(0.78f, 0.8f, 0.84f), dark = new Color(0.2f, 0.2f, 0.22f);
        float cx = r.center.x, w = r.width, h = r.height;
        Matrix4x4 m = GUI.matrix;
        GUIUtility.RotateAroundPivot(-35f, r.center);
        switch (t)
        {
            case Tool.Sword:
                Hud.Fill(new Rect(cx - w * 0.06f, r.y, w * 0.12f, h * 0.68f), iron, 3);
                Hud.Fill(new Rect(cx - w * 0.25f, r.y + h * 0.66f, w * 0.5f, h * 0.07f), dark, 2);
                Hud.Fill(new Rect(cx - w * 0.05f, r.y + h * 0.72f, w * 0.1f, h * 0.24f), wood, 2);
                break;
            case Tool.Hammer:
                Hud.Fill(new Rect(cx - w * 0.05f, r.y + h * 0.15f, w * 0.1f, h * 0.85f), wood, 2);
                Hud.Fill(new Rect(cx - w * 0.28f, r.y + h * 0.05f, w * 0.56f, h * 0.22f), dark, 4);
                break;
            case Tool.Axe:
                Hud.Fill(new Rect(cx - w * 0.05f, r.y + h * 0.05f, w * 0.1f, h * 0.95f), wood, 2);
                Hud.Fill(new Rect(cx + w * 0.02f, r.y + h * 0.05f, w * 0.3f, h * 0.3f), iron, 8);
                break;
            case Tool.Pickaxe:
                Hud.Fill(new Rect(cx - w * 0.05f, r.y + h * 0.1f, w * 0.1f, h * 0.9f), wood, 2);
                Hud.Fill(new Rect(cx - w * 0.4f, r.y + h * 0.06f, w * 0.8f, h * 0.1f), iron, 5);
                break;
            case Tool.Bow:
                Hud.Fill(new Rect(cx - w * 0.3f, r.y, w * 0.12f, h), wood, 6);
                Hud.Fill(new Rect(cx - w * 0.2f, r.y + h * 0.02f, w * 0.03f, h * 0.96f), new Color(0.9f, 0.88f, 0.8f), 1);
                break;
            case Tool.Staff:
                Hud.Fill(new Rect(cx - w * 0.05f, r.y + h * 0.15f, w * 0.1f, h * 0.85f), wood, 2);
                Hud.Fill(new Rect(cx - w * 0.14f, r.y, w * 0.28f, h * 0.22f), new Color(0.65f, 0.4f, 1f), 8);
                break;
            default:
                Hud.Fill(new Rect(cx - w * 0.3f, r.y + h * 0.3f, w * 0.6f, h * 0.22f), dark, 4);
                Hud.Fill(new Rect(cx - w * 0.25f, r.y + h * 0.48f, w * 0.16f, h * 0.3f), dark, 3);
                Hud.Fill(new Rect(cx + w * 0.05f, r.y + h * 0.35f, w * 0.18f, h * 0.08f), new Color(0.3f, 0.9f, 1f), 3);
                break;
        }
        GUI.matrix = m;
    }

    static void ResIcon(Rect r, ResourceType t, bool small)
    {
        Color c = ResourcePickup.ColorOf(t);
        switch (t)
        {
            case ResourceType.Wood:
                Hud.Fill(new Rect(r.x, r.y + r.height * 0.25f, r.width, r.height * 0.5f), c, r.height * 0.25f);
                Hud.Fill(new Rect(r.xMax - r.height * 0.5f, r.y + r.height * 0.25f, r.height * 0.5f, r.height * 0.5f), new Color(0.75f, 0.58f, 0.35f), r.height * 0.25f);
                break;
            case ResourceType.Plank:
                for (int i = 0; i < 3; i++) Hud.Fill(new Rect(r.x, r.y + r.height * (0.2f + i * 0.22f), r.width, r.height * 0.16f), c * (1f - i * 0.08f), 2);
                break;
            case ResourceType.Arrow:
                for (int i = 0; i < 3; i++)
                {
                    float x = r.x + r.width * (0.3f + i * 0.2f);
                    Hud.Fill(new Rect(x, r.y, Mathf.Max(2f, r.width * 0.05f), r.height), c, 1);
                    Hud.Fill(new Rect(x - r.width * 0.05f, r.y, r.width * 0.15f, r.height * 0.15f), new Color(0.6f, 0.6f, 0.65f), 2);
                }
                break;
            case ResourceType.Lailillium:
            {
                Matrix4x4 m = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, r.center);
                float s = Mathf.Min(r.width, r.height) * 0.62f;
                Hud.Fill(new Rect(r.center.x - s / 2f, r.center.y - s / 2f, s, s), c, 3);
                GUI.matrix = m;
                break;
            }
            case ResourceType.StoneBlock:
                Hud.Fill(new Rect(r.x + r.width * 0.1f, r.y + r.height * 0.15f, r.width * 0.8f, r.height * 0.7f), c, 2);
                Hud.Fill(new Rect(r.x + r.width * 0.1f, r.y + r.height * 0.48f, r.width * 0.8f, 2f), c * 0.7f, 0);
                break;
            default:
                Hud.Fill(new Rect(r.x + r.width * 0.12f, r.y + r.height * 0.18f, r.width * 0.76f, r.height * 0.64f), c, r.height * 0.3f);
                break;
        }
    }
}

// Какое окно сейчас открыто (сумка, станок, меню построек). Одновременно — только одно.
// Пока окно открыто, курсор свободен и камера не крутится.
public static class Panels
{
    public static string Current { get; private set; }

    public static bool Is(string name) => Current == name;
    public static bool Any => Current != null;

    public static bool Open(string name)
    {
        if (Current != null && Current != name) return false;
        Current = name;
        PlayerCamera.BlockCursorLock = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        return true;
    }

    public static void Close(string name, bool relock)
    {
        if (Current != name) return;
        Current = null;
        PlayerCamera.BlockCursorLock = false;
        if (relock)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}
