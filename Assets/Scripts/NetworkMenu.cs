using System.Net;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Главное меню:
//   карточки режима: «Сюжет» открывает карту мира с главами (пока открыта только первая), «Оборона» — сразу бой без конца;
//   «Играть одному»            — мир только для тебя
//   «Создать мир для друзей»   — друзья смогут подключиться по твоему адресу
//   «Подключиться»             — зайти в мир друга по его адресу
public class NetworkMenu : MonoBehaviour
{
    public ushort port = 7777;

    string address = "127.0.0.1";
    string status = "";
    string myAddresses = "";
    bool hostingForFriends;
    static bool showMap;
    static int pickedChapter = -1;

    NetworkManager Net => NetworkManager.Singleton;

    void Start()
    {
        myAddresses = LocalAddresses();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (Net != null) Net.OnClientDisconnectCallback += OnDisconnected;
    }

    void OnDestroy()
    {
        if (Net != null) Net.OnClientDisconnectCallback -= OnDisconnected;
    }

    void OnDisconnected(ulong clientId)
    {
        if (Net == null || Net.IsServer) return;
        status = "Не удалось подключиться или связь пропала.\nПерезапусти игру (▶ два раза) и попробуй снова.";
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    UnityTransport Transport => Net != null ? Net.GetComponent<UnityTransport>() : null;

    void PlaySolo()
    {
        Transport.SetConnectionData("127.0.0.1", port, "127.0.0.1");
        hostingForFriends = false;
        if (!Net.StartHost()) status = "Не получилось запустить мир.";
    }

    void HostForFriends()
    {
        Transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
        hostingForFriends = true;
        if (!Net.StartHost()) status = "Не получилось создать мир. Может, порт " + port + " занят?";
    }

    void Join()
    {
        Transport.SetConnectionData(address.Trim(), port);
        status = "Подключаюсь к " + address + "...";
        if (!Net.StartClient()) status = "Не получилось начать подключение.";
    }

    void OnGUI()
    {
        if (Net == null) { GUI.Label(new Rect(20, 20, 600, 30), "Нет NetworkManager в сцене", Hud.Big); return; }

        if (Net.IsListening)
        {
            // В игре: показываем адрес хоста и сколько игроков
            if (Net.IsServer && hostingForFriends)
                GUI.Label(new Rect(Screen.width - 420, 10, 410, 60),
                          "Твой адрес для друзей: " + myAddresses + "\nИгроков: " + Net.ConnectedClientsIds.Count, Hud.Small);
            if (!Net.IsServer && !Net.IsConnectedClient)
                GUI.Label(new Rect(Screen.width / 2f - 200, Screen.height / 2f, 600, 30), status, Hud.Big);
            return;
        }

        if (showMap) { DrawWorldMap(); return; }

        // Меню
        float w = 380, x = Screen.width / 2f - w / 2f, y = Screen.height / 2f - 260;
        GUI.DrawTexture(new Rect(x - 20, y - 20, w + 40, 540), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, new Color(0, 0, 0, 0.7f), 0, 10);
        GUI.Label(new Rect(x, y, w, 40), "EIRION", Hud.Big);
        y += 46;
        // Режим — две карточки
        GUI.Label(new Rect(x, y, w, 22), "Режим (для друзей решает тот, кто создаёт мир):", Hud.Tiny);
        y += 24;
        ModeCard(new Rect(x, y, w / 2f - 5, 92), true, "Сюжет", "Карта мира\nи главы истории");
        ModeCard(new Rect(x + w / 2f + 5, y, w / 2f - 5, 92), false, "Оборона", "Без конца: держись,\nсколько сможешь");
        y += 104;
        if (GUI.Button(new Rect(x, y, w, 40), "Играть одному")) PlaySolo();
        y += 50;
        if (GUI.Button(new Rect(x, y, w, 40), "Создать мир для друзей")) HostForFriends();
        y += 60;
        GUI.Label(new Rect(x, y, w, 24), "Адрес друга:", Hud.Small);
        y += 26;
        address = GUI.TextField(new Rect(x, y, w, 30), address);
        y += 40;
        if (GUI.Button(new Rect(x, y, w, 40), "Подключиться")) Join();
        y += 50;
        GUI.Label(new Rect(x, y, w, 80), status, Hud.Small);
    }

    static void ModeCard(Rect r, bool story, string title, string text)
    {
        bool on = StoryDirector.StoryMode == story;
        bool hover = r.Contains(Event.current.mousePosition);
        Hud.Fill(r, on ? new Color(0.75f, 0.52f, 0.18f, 0.95f) : hover ? new Color(1f, 1f, 1f, 0.16f) : new Color(1f, 1f, 1f, 0.08f), 10);
        GUI.Label(new Rect(r.x + 12, r.y + 8, r.width - 24, 26), title, Hud.Title);
        GUI.Label(new Rect(r.x + 12, r.y + 36, r.width - 24, 52), text, Hud.Small);
        if (GUI.Button(r, GUIContent.none, GUIStyle.none))
        {
            StoryDirector.StoryMode = story;
            if (story) { showMap = true; pickedChapter = -1; }
        }
    }

    // ================= Карта мира: главы сюжета =================
    class Chapter { public string title, place, text; public Vector2 at; public bool open; }
    static readonly Chapter[] Chapters =
    {
        new Chapter { title = "Глава 1. Брошенные на границе", place = "Форт у Раскола, восток Торна", at = new Vector2(0.53f, 0.47f), open = true,
                      text = "Король Конта Вердан набирает добровольцев, чтобы отстроить крепость у самого Раскола. Тото Миссури, строитель из Густода, записывается одним из первых." },
        new Chapter { title = "Глава 2. Цепи Протоса", place = "Протос", at = new Vector2(0.16f, 0.78f), text = "Пока закрыто." },
        new Chapter { title = "Глава 3. Скала Офелия", place = "Скала Офелия", at = new Vector2(0.2f, 0.18f), text = "Пока закрыто." },
        new Chapter { title = "Глава 4. Северные земли", place = "Северные земли", at = new Vector2(0.4f, 0.12f), text = "Пока закрыто." },
        new Chapter { title = "Глава 5. Туник", place = "Туник", at = new Vector2(0.07f, 0.44f), text = "Пока закрыто." },
        new Chapter { title = "Глава 6. Красные земли", place = "Красные земли", at = new Vector2(0.4f, 0.84f), text = "Пока закрыто." },
        new Chapter { title = "Глава 7. Семимилион", place = "Семимилион, за Расколом", at = new Vector2(0.78f, 0.42f), text = "Пока закрыто." },
    };

    // Суша: несколько скруглённых пятен на карту (x, y, ширина, высота в долях карты)
    static readonly Vector4[] Thorn = { new Vector4(0.22f, 0.26f, 0.32f, 0.46f), new Vector4(0.28f, 0.2f, 0.2f, 0.18f), new Vector4(0.3f, 0.55f, 0.24f, 0.22f), new Vector4(0.42f, 0.34f, 0.13f, 0.3f), new Vector4(0.17f, 0.4f, 0.1f, 0.2f) };
    static readonly Vector4[] North = { new Vector4(0.28f, 0.05f, 0.24f, 0.12f), new Vector4(0.36f, 0.03f, 0.12f, 0.08f) };
    static readonly Vector4[] Red = { new Vector4(0.3f, 0.78f, 0.2f, 0.14f), new Vector4(0.36f, 0.75f, 0.1f, 0.08f) };
    static readonly Vector4[] Protos = { new Vector4(0.08f, 0.72f, 0.14f, 0.13f) };
    static readonly Vector4[] Tunik = { new Vector4(0.02f, 0.38f, 0.09f, 0.13f) };
    static readonly Vector4[] Ofelia = { new Vector4(0.17f, 0.15f, 0.05f, 0.06f) };
    static readonly Vector4[] East = { new Vector4(0.6f, 0.18f, 0.3f, 0.6f), new Vector4(0.66f, 0.12f, 0.2f, 0.2f), new Vector4(0.64f, 0.66f, 0.22f, 0.2f) };

    static void Land(Rect m, Vector4[] blobs, Color c)
    {
        foreach (Vector4 b in blobs)
        {
            Rect r = new Rect(m.x + b.x * m.width, m.y + b.y * m.height, b.z * m.width, b.w * m.height);
            Hud.Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(0.85f, 0.8f, 0.6f, 0.25f), Mathf.Min(r.width, r.height) * 0.45f);   // берег
            Hud.Fill(r, c, Mathf.Min(r.width, r.height) * 0.45f);
        }
    }

    static void MapLabel(Rect m, float x, float y, string text, GUIStyle st)
    {
        GUI.Label(new Rect(m.x + x * m.width - 100, m.y + y * m.height - 10, 200, 20), text, st);
    }

    void DrawWorldMap()
    {
        Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.03f, 0.04f, 0.06f, 1f));
        GUI.Label(new Rect(30, 18, 600, 34), "КАРТА ЭЙРИОНА", Hud.Big);
        GUI.Label(new Rect(30, 50, 700, 20), "Выбери главу. Открытые главы светятся, остальные откроются в следующих версиях.", Hud.Tiny);

        float panelW = Mathf.Min(360f, Screen.width * 0.3f);
        Rect m = new Rect(30, 80, Screen.width - panelW - 80, Screen.height - 110);
        Hud.Fill(m, new Color(0.08f, 0.16f, 0.24f, 1f), 16);                                   // море
        for (int i = 1; i < 8; i++)                                                              // сетка широт
            Hud.Fill(new Rect(m.x + 10, m.y + m.height * i / 8f, m.width - 20, 1), new Color(1f, 1f, 1f, 0.04f));

        Land(m, Thorn, new Color(0.3f, 0.42f, 0.25f));
        Land(m, North, new Color(0.72f, 0.78f, 0.82f));
        Land(m, Red, new Color(0.55f, 0.25f, 0.18f));
        Land(m, Protos, new Color(0.62f, 0.62f, 0.55f));
        Land(m, Tunik, new Color(0.35f, 0.5f, 0.32f));
        Land(m, Ofelia, new Color(0.45f, 0.43f, 0.4f));
        Land(m, East, new Color(0.22f, 0.24f, 0.2f));
        // тьма над востоком
        Rect dark = new Rect(m.x + m.width * 0.57f, m.y, m.width * 0.43f, m.height);
        Hud.Fill(dark, new Color(0.02f, 0.0f, 0.05f, 0.62f), 16);
        // Раскол: ломаная трещина с севера на юг
        float[] xs = { 0.56f, 0.585f, 0.555f, 0.58f, 0.56f, 0.59f, 0.565f, 0.575f };
        for (int i = 0; i < xs.Length; i++)
        {
            float y0 = 0.04f + i * 0.115f;
            Rect seg = new Rect(m.x + xs[i] * m.width - 4, m.y + y0 * m.height, 8, m.height * 0.12f);
            Hud.Fill(new Rect(seg.x - 4, seg.y, seg.width + 8, seg.height), new Color(0.5f, 0.15f, 0.8f, 0.25f), 6);
            Hud.Fill(seg, new Color(0.05f, 0f, 0.08f, 1f), 4);
        }

        GUIStyle land = new GUIStyle(Hud.CenterTiny) { fontStyle = FontStyle.Bold };
        MapLabel(m, 0.34f, 0.44f, "ТОРН", new GUIStyle(Hud.CenterBig) { normal = { textColor = new Color(1f, 1f, 1f, 0.35f) } });
        MapLabel(m, 0.36f, 0.3f, "Конт", land);
        MapLabel(m, 0.27f, 0.6f, "Густод", land);
        MapLabel(m, 0.5f, 0.27f, "Трео", land);
        MapLabel(m, 0.4f, 0.04f, "Северные земли", land);
        MapLabel(m, 0.4f, 0.93f, "Красные земли", land);
        MapLabel(m, 0.15f, 0.88f, "Протос", land);
        MapLabel(m, 0.07f, 0.53f, "Туник", land);
        MapLabel(m, 0.2f, 0.11f, "Скала Офелия", land);
        MapLabel(m, 0.57f, 0.96f, "РАСКОЛ", new GUIStyle(Hud.CenterTiny) { normal = { textColor = new Color(0.8f, 0.6f, 1f, 0.9f) } });
        MapLabel(m, 0.76f, 0.52f, "Семимилион", land);

        // квадраты глав
        for (int i = 0; i < Chapters.Length; i++)
        {
            Chapter c = Chapters[i];
            float size = c.open ? 44f : 34f;
            Rect r = new Rect(m.x + c.at.x * m.width - size / 2f, m.y + c.at.y * m.height - size / 2f, size, size);
            bool hover = r.Contains(Event.current.mousePosition);
            bool picked = pickedChapter == i;
            if (c.open)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 3f);
                Hud.Fill(new Rect(r.x - 6 - pulse * 3, r.y - 6 - pulse * 3, r.width + 12 + pulse * 6, r.height + 12 + pulse * 6), new Color(1f, 0.75f, 0.3f, 0.25f), 10);
                Hud.Fill(r, picked || hover ? new Color(1f, 0.82f, 0.4f) : new Color(0.9f, 0.62f, 0.22f), 8);
            }
            else Hud.Fill(r, hover || picked ? new Color(0.5f, 0.5f, 0.55f, 0.95f) : new Color(0.25f, 0.25f, 0.28f, 0.95f), 6);
            GUI.Label(r, (i + 1).ToString(), new GUIStyle(Hud.Center) { normal = { textColor = c.open ? new Color(0.15f, 0.08f, 0f) : new Color(1f, 1f, 1f, 0.45f) } });
            if (hover) GUI.Label(new Rect(r.center.x - 120, r.yMax + 2, 240, 20), c.open ? c.place : "закрыто", Hud.CenterTiny);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) pickedChapter = i;
        }

        // карточка главы справа
        Rect p = new Rect(Screen.width - panelW - 30, 80, panelW, Screen.height - 110);
        Hud.Fill(p, new Color(0.12f, 0.1f, 0.08f, 0.97f), 14);
        float x = p.x + 18, w = p.width - 36, y = p.y + 18;
        GUIStyle wrap = new GUIStyle(Hud.Small) { wordWrap = true };
        if (pickedChapter < 0)
        {
            GUI.Label(new Rect(x, y, w, 60), "Нажми на квадрат главы на карте.", wrap);
            y += 70;
        }
        else
        {
            Chapter c = Chapters[pickedChapter];
            GUI.Label(new Rect(x, y, w, 50), c.title, Hud.Title);
            y += 50;
            GUI.Label(new Rect(x, y, w, 20), c.place, Hud.Tiny);
            y += 28;
            float th = wrap.CalcHeight(new GUIContent(c.text), w);
            GUI.Label(new Rect(x, y, w, th), c.text, wrap);
            y += th + 20;
            if (c.open)
            {
                if (MapButton(new Rect(x, y, w, 44), "Играть одному", true)) { showMap = false; StoryDirector.StoryMode = true; PlaySolo(); }
                y += 54;
                if (MapButton(new Rect(x, y, w, 44), "Создать мир для друзей", false)) { showMap = false; StoryDirector.StoryMode = true; HostForFriends(); }
                y += 54;
            }
            else
            {
                Hud.Fill(new Rect(x, y, w, 44), new Color(1f, 1f, 1f, 0.06f), 8);
                GUI.Label(new Rect(x, y, w, 44), "Закрыто: пройди предыдущие главы", Hud.CenterTiny);
                y += 54;
            }
        }
        if (MapButton(new Rect(x, p.yMax - 62, w, 44), "← Назад в меню", false)) showMap = false;
        if (status.Length > 0) GUI.Label(new Rect(x, p.yMax - 130, w, 60), status, wrap);
    }

    static bool MapButton(Rect r, string text, bool main)
    {
        bool hover = r.Contains(Event.current.mousePosition);
        Hud.Fill(r, main ? (hover ? new Color(1f, 0.8f, 0.38f) : new Color(0.85f, 0.6f, 0.22f)) : (hover ? new Color(1f, 1f, 1f, 0.22f) : new Color(1f, 1f, 1f, 0.1f)), 8);
        GUI.Label(r, text, new GUIStyle(Hud.Center) { normal = { textColor = main ? new Color(0.15f, 0.08f, 0f) : Color.white } });
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    static string LocalAddresses()
    {
        try
        {
            string result = "";
            foreach (IPAddress ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                    result += (result.Length > 0 ? ", " : "") + ip;
            return result.Length > 0 ? result : "не найден";
        }
        catch { return "не найден"; }
    }
}
