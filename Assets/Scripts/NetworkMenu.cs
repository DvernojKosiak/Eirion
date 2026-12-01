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
    // Расположение — по схеме из лора: север сверху, Светлая половина слева, за разломом — Тёмная
    static readonly Chapter[] Chapters =
    {
        new Chapter { title = "Глава 1. Брошенные на границе", place = "Крепость у разлома, восток Торна", at = new Vector2(0.395f, 0.40f), open = true,
                      text = "Король Конта Вердан набирает строителей, чтобы отстроить крепость у самого разлома. Тото Миссури, строитель из Густода, записывается одним из первых." },
        new Chapter { title = "Глава 2. Побег с Протоса", place = "Протос, темница князя", at = new Vector2(0.27f, 0.765f), open = true,
                      text = "Тото в темнице князя Протоса. Сосед по камере — гоблин Шпак, и у него есть план. Побег, корабль, морские захватчики и шторм." },
        new Chapter { title = "Глава 3. Скала Офелия", place = "Скала Офелия", at = new Vector2(0.149f, 0.66f), text = "Пока закрыто." },
        new Chapter { title = "Глава 4. Густод и Трео", place = "Густод, Трео", at = new Vector2(0.14f, 0.26f), text = "Пока закрыто." },
        new Chapter { title = "Глава 5. Похищение", place = "Конт", at = new Vector2(0.19f, 0.36f), text = "Пока закрыто." },
        new Chapter { title = "Глава 6. Возвращение в крепость", place = "Крепость у разлома", at = new Vector2(0.395f, 0.50f), text = "Пока закрыто." },
        new Chapter { title = "Глава 7. Север и Семимилион", place = "Северные земли, Семимилион", at = new Vector2(0.752f, 0.385f), text = "Пока закрыто." },
        new Chapter { title = "Глава 8. Финал в Конте", place = "Конт", at = new Vector2(0.3f, 0.4f), text = "Пока закрыто." },
    };

    // Земля — овал (x, y, ширина, высота в долях карты)
    static void Oval(Rect m, float x, float y, float w, float h, Color fill, Color edge)
    {
        Rect r = new Rect(m.x + x * m.width, m.y + y * m.height, w * m.width, h * m.height);
        float rad = Mathf.Min(r.width, r.height) * 0.5f;
        Hud.Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), edge, rad + 2);
        Hud.Fill(r, fill, rad);
    }

    static void MapLabel(Rect m, float x, float y, string text, GUIStyle st)
    {
        GUI.Label(new Rect(m.x + x * m.width - 110, m.y + y * m.height - 11, 220, 22), text, st);
    }

    static void Dot(Rect m, float x, float y, float size, Color c)
    {
        Hud.Fill(new Rect(m.x + x * m.width - size / 2f, m.y + y * m.height - size / 2f, size, size), c, size / 2f);
    }

    // Разлом: зубчатая линия сверху вниз
    static void Rift(Rect m, float x)
    {
        Color red = new Color(0.82f, 0.22f, 0.2f);
        int teeth = 24;
        float step = m.height / teeth;
        for (int i = 0; i < teeth; i++)
        {
            float cx = m.x + x * m.width;
            Vector2 a = new Vector2(cx + (i % 2 == 0 ? -7f : 7f), m.y + i * step);
            Vector2 b = new Vector2(cx + (i % 2 == 0 ? 7f : -7f), m.y + (i + 1) * step);
            Vector2 d = b - a;
            float len = d.magnitude;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(ang, a);
            Hud.Fill(new Rect(a.x, a.y - 2f, len, 4f), red, 2f);
            GUI.matrix = old;
        }
    }

    void DrawWorldMap()
    {
        Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.05f, 0.05f, 0.06f, 1f));
        GUI.Label(new Rect(30, 16, 900, 34), "Разлом делит Эйрион: Торн и Протос на свету, Семимилион в сердце тьмы", Hud.Big);
        GUI.Label(new Rect(30, 48, 800, 20), "Выбери главу. Открытые главы светятся, остальные откроются в следующих версиях.", Hud.Tiny);

        float panelW = Mathf.Min(360f, Screen.width * 0.3f);
        float mw = Screen.width - panelW - 80, mh = Screen.height - 110;
        mw = Mathf.Min(mw, mh * 1.66f); mh = mw / 1.66f;       // пропорции схемы
        Rect m = new Rect(30, 80, mw, mh);
        Color sea = new Color(0.93f, 0.91f, 0.86f), darkHalf = new Color(0.8f, 0.79f, 0.78f);
        Color land = new Color(0.98f, 0.86f, 0.8f), landDark = new Color(0.9f, 0.8f, 0.75f), edge = new Color(0.9f, 0.4f, 0.2f);
        Hud.Fill(m, sea, 12);
        Hud.Fill(new Rect(m.x + m.width * 0.473f, m.y, m.width * 0.49f, m.height), darkHalf, 0);

        // Светлая половина
        Oval(m, 0.04f, 0.08f, 0.38f, 0.55f, land, edge);                       // Торн
        Oval(m, 0.205f, 0.685f, 0.185f, 0.13f, land, edge);                    // Протос
        // Тёмная половина
        Oval(m, 0.432f, 0.03f, 0.37f, 0.2f, landDark, edge);                   // Северные земли
        Oval(m, 0.642f, 0.34f, 0.22f, 0.255f, landDark, new Color(0.8f, 0.2f, 0.2f));   // Семимилион
        Oval(m, 0.613f, 0.724f, 0.296f, 0.14f, landDark, edge);                // Красные земли
        Oval(m, 0.454f, 0.855f, 0.135f, 0.11f, landDark, edge);                // Туник
        Rift(m, 0.465f);
        Rift(m, 0.965f);

        GUIStyle big = new GUIStyle(Hud.CenterBig) { normal = { textColor = new Color(0.1f, 0.08f, 0.07f) } };
        GUIStyle name = new GUIStyle(Hud.Center) { fontStyle = FontStyle.Normal, normal = { textColor = new Color(0.1f, 0.08f, 0.07f) } };
        GUIStyle small = new GUIStyle(Hud.CenterTiny) { normal = { textColor = new Color(0.3f, 0.28f, 0.26f) } };
        // города Торна
        Dot(m, 0.226f, 0.23f, 16f, new Color(0.65f, 0.7f, 0.85f));               // озеро Густода
        Dot(m, 0.226f, 0.23f, 8f, Color.black);
        MapLabel(m, 0.3f, 0.23f, "Густод", name);
        MapLabel(m, 0.3f, 0.27f, "озёрный город", small);
        Dot(m, 0.086f, 0.316f, 8f, Color.black);
        MapLabel(m, 0.086f, 0.355f, "Трео", name);
        Dot(m, 0.247f, 0.33f, 8f, Color.black);
        MapLabel(m, 0.3f, 0.33f, "Конт", new GUIStyle(name) { fontStyle = FontStyle.Bold });
        Dot(m, 0.21f, 0.55f, 8f, Color.black);
        MapLabel(m, 0.27f, 0.55f, "Тривения", name);
        MapLabel(m, 0.16f, 0.46f, "Торн", big);
        Hud.Fill(new Rect(m.x + 0.395f * m.width - 6, m.y + 0.4f * m.height - 6, 12, 12), new Color(0.15f, 0.45f, 0.85f), 2);
        MapLabel(m, 0.395f, 0.345f, "Крепость", new GUIStyle(small) { fontStyle = FontStyle.Bold });
        // остальное
        Hud.Fill(new Rect(m.x + 0.149f * m.width - 7, m.y + 0.709f * m.height - 7, 14, 14), Color.black, 7);
        Hud.Fill(new Rect(m.x + 0.149f * m.width - 5, m.y + 0.709f * m.height - 5, 10, 10), sea, 5);
        MapLabel(m, 0.149f, 0.755f, "Скала Офелия", name);
        MapLabel(m, 0.33f, 0.745f, "Протос", name);
        MapLabel(m, 0.62f, 0.1f, "Северные земли", name);
        MapLabel(m, 0.62f, 0.15f, "гоблины", small);
        MapLabel(m, 0.752f, 0.44f, "Семимилион", new GUIStyle(name) { fontStyle = FontStyle.Bold });
        MapLabel(m, 0.752f, 0.49f, "станция «Поток»", small);
        MapLabel(m, 0.76f, 0.77f, "Красные земли", name);
        MapLabel(m, 0.76f, 0.81f, "бывшие земли гномов", small);
        MapLabel(m, 0.52f, 0.91f, "Туник", name);
        GUI.Label(new Rect(m.x + 16, m.yMax - 26, 300, 20), "Светлая половина", new GUIStyle(Hud.Tiny) { normal = { textColor = new Color(0.3f, 0.3f, 0.3f) } });
        GUI.Label(new Rect(m.xMax - 316, m.yMax - 26, 300, 20), "Тёмная половина", new GUIStyle(Hud.Tiny) { alignment = TextAnchor.UpperRight, normal = { textColor = new Color(0.3f, 0.3f, 0.3f) } });

        // квадраты глав
        for (int i = 0; i < Chapters.Length; i++)
        {
            Chapter c = Chapters[i];
            float size = c.open ? 34f : 26f;
            Rect r = new Rect(m.x + c.at.x * m.width - size / 2f, m.y + c.at.y * m.height - size / 2f, size, size);
            bool hover = r.Contains(Event.current.mousePosition);
            bool picked = pickedChapter == i;
            if (c.open)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 3f);
                Hud.Fill(new Rect(r.x - 6 - pulse * 3, r.y - 6 - pulse * 3, r.width + 12 + pulse * 6, r.height + 12 + pulse * 6), new Color(1f, 0.75f, 0.3f, 0.25f), 10);
                Hud.Fill(r, picked || hover ? new Color(1f, 0.82f, 0.4f) : new Color(0.9f, 0.62f, 0.22f), 8);
            }
            else Hud.Fill(r, hover || picked ? new Color(0.45f, 0.45f, 0.5f, 0.95f) : new Color(0.3f, 0.3f, 0.33f, 0.85f), 5);
            GUI.Label(r, (i + 1).ToString(), new GUIStyle(Hud.Center) { normal = { textColor = c.open ? new Color(0.15f, 0.08f, 0f) : new Color(1f, 1f, 1f, 0.45f) } });
            if (hover)
            {
                Rect tip = new Rect(r.center.x - 120, r.yMax + 4, 240, 22);
                Hud.Fill(tip, new Color(0f, 0f, 0f, 0.75f), 6);
                GUI.Label(tip, c.open ? c.place : c.title + " · закрыто", Hud.CenterTiny);
            }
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
                if (MapButton(new Rect(x, y, w, 44), "Играть одному", true)) { showMap = false; StoryDirector.StoryMode = true; StoryDirector.StartChapter = pickedChapter + 1; PlaySolo(); }
                y += 54;
                if (MapButton(new Rect(x, y, w, 44), "Создать мир для друзей", false)) { showMap = false; StoryDirector.StoryMode = true; StoryDirector.StartChapter = pickedChapter + 1; HostForFriends(); }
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
