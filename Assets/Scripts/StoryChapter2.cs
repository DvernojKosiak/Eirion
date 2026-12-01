using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// СЮЖЕТ. Глава 2 «Побег с Протоса» (черновик).
//
//  20 Пробуждение: темница князя на Протосе (сценка).
//  21 Камера: соседи-узники, гоблин Шпак. Поговорить со Шпаком — у него план.
//  22 Побег: Шпак вскрывает замки. Забрать вещи в караулке, пробраться к гавани. Стража не должна увидеть
//     (у стражника над головой «?» — подозревает, «!» — увидел: назад в коридор).
//  23 Прыжок на корабль, корабль уходит в море (сценка).
//  24 Бой на палубе: морские захватчики идут на абордаж, три волны.
//  25 Шторм (сценка): буря три дня, обломки выносит к скале Офелия. Конец главы.
public partial class StoryDirector
{
    public static int StartChapter = 1;          // с какой главы начать (выбор на карте мира)

    public const int C2Wake = 20, C2Cell = 21, C2Sneak = 22, C2Ship = 23, C2Fight = 24, C2Storm = 25, C2End = 26;

    [Header("Глава 2 (ставит EirionSceneBuilder)")]
    public Vector3 c2Cell;                 // камера Тото
    public Vector3 c2Corridor;             // куда возвращают, если заметила стража
    public Vector3 c2Gangway;              // у трапа корабля в гавани
    public Vector3 c2Sea;                  // где корабль стоит в море (бой)
    public Vector3 c2Rock;                 // скала Офелия (конец главы)
    public Transform c2DoorPlayer, c2DoorShpak;
    public Transform c2Ship;               // корабль: стоит в гавани, потом уходит в море
    public GameObject c2RaiderBoat;        // лодка захватчиков у борта
    public Vector3 c2ShipDock;

    // ---- хост ----
    float shpakTalkAt = -1f;
    int raiderWaves;
    // ---- у каждого ----
    readonly Dictionary<Volunteer, float> suspicion = new Dictionary<Volunteer, float>();
    Vector3 checkpoint;
    float flashUntil, nextLightning;
    float doorOpen;
    bool stormSaved;
    Color savedAmbient, savedFog;
    float savedFogDensity;
    float storm;   // 0..1 — насколько темно и страшно

    static readonly Dictionary<string, string[]> ScriptC2 = new Dictionary<string, string[]>
    {
        { "c2.wake", new[] {
            Narr, "Протос. Остров, откуда когда-то бежал Моррис. Теперь сюда свозят беглецов с Торна.",
            Narr, "Тото очнулся в темнице князя. Без вещей. Без отряда.",
            "Шпак", "Эй. Эй, сосед! Живой? Ну наконец-то. Третий день храпишь.",
        } },
        { "c2.cell", new[] {
            "Ойген", "Ещё один с Торна... Сынок, отсюда не уходят.",
            "Лис", "Ойген, хватит. Пусть хоть день поживёт с надеждой.",
        } },
        { "c2.shpak", new[] {
            "Шпак", "Я Шпак. Гоблин, если ты не заметил. Нас выгнали с Протоса давным-давно, а меня вот поймали обратно.",
            "Тото", "Тото. Строитель из Густода.",
            "Шпак", "Строитель? Значит, знаешь, где у стены слабое место. Слушай меня.",
            "Шпак", "Каждую ночь в гавани стоит торговый корабль. На рассвете он уходит.",
            "Шпак", "Замки я вскрою. А ты иди тихо, держись за ящиками. Стража не должна тебя увидеть.",
            "Тото", "А если увидит?",
            "Шпак", "Тогда обратно сюда. Если повезёт.",
        } },
        { "c2.out", new[] {
            "Шпак", "Тихо... Держи свой меч, я стащил его у караульного. Лук твой лежит в караулке, налево.",
            "Шпак", "Гавань на юге. Я за тобой.",
        } },
        { "c2.caught", new[] {
            "Стражник Протоса", "Стоять! Назад, раб!",
        } },
        { "c2.ship", new[] {
            Narr, "Они прыгнули на палубу, когда корабль уже отдавал швартовы.",
            "Шпак", "Получилось! Тото, мы свободны!",
        } },
        { "c2.fight", new[] {
            "Шпак", "Парус на горизонте! Чёрный! Это морские захватчики!",
            "Шпак", "Они идут на абордаж! Держи палубу!",
        } },
        { "c2.fight2", new[] {
            "Шпак", "Ещё лезут! С кормы!",
        } },
        { "c2.fight3", new[] {
            "Шпак", "Последние! Тото, небо... Смотри, какое небо!",
        } },
        { "c2.storm", new[] {
            Narr, "Захватчиков сбросили в море. Но с запада уже шла буря, какой Тото не видел никогда.",
            "Шпак", "Держись за мачту! Держись!",
            Narr, "Шторм ломал корабль три дня. На рассвете четвёртого волны выбросили обломки к безымянной скале между Торном и Протосом.",
            Narr, "К той самой скале, у которой когда-то спасся Моррис.",
        } },
    };

    static readonly string[] C2Names = { "Темница", "Темница", "Побег", "Гавань", "Абордаж", "Шторм", "Шторм" };
    string C2StageName() => stage - C2Wake >= 0 && stage - C2Wake < C2Names.Length ? C2Names[stage - C2Wake] : "";

    static Volunteer Shpak() => Volunteer.FindByName("Шпак");

    string C2QuestKey(Volunteer v)
    {
        if (v.role == VolunteerRole.Goblin && stage == C2Cell) return "c2.shpak";
        return null;
    }

    void HandleC2Event(int arg)
    {
        if (arg == 2 && stage == C2Sneak) EnterStage(C2Ship);
    }

    // ================= Вход в этап: у каждого =================
    void EnterLocalC2(int s)
    {
        if (airship != null) airship.Hide();
        if (protosShip != null) protosShip.Hide();
        PlayerHotbar hb = LocalHotbar;
        switch (s)
        {
            case C2Wake:
                if (hb != null) hb.KeepOnly();
                checkpoint = c2Cell;
                TeleportLocal(c2Cell);
                if (c2Ship != null) c2Ship.position = c2ShipDock;
                if (c2RaiderBoat != null) c2RaiderBoat.SetActive(false);
                PlayC2Wake();
                break;
            case C2Cell:
                checkpoint = c2Cell;
                Play("c2.cell");
                break;
            case C2Sneak:
                checkpoint = c2Corridor;
                if (hb != null) hb.Give(Tool.Sword);
                Play("c2.out");
                break;
            case C2Ship:
                PlayC2Ship();
                break;
            case C2Fight:
                checkpoint = c2Sea + Vector3.up * 2.6f;
                if (c2Ship != null) c2Ship.position = c2Sea;
                if (c2RaiderBoat != null) c2RaiderBoat.SetActive(true);
                if (!CinematicOn) TeleportLocal(checkpoint);
                Play("c2.fight");
                break;
            case C2Storm:
                PlayC2Storm();
                break;
        }
        if (PlayerHealth.Local != null) PlayerHealth.Local.respawnPoint = checkpoint;
    }

    // ================= Вход в этап: только хост =================
    void EnterHostC2(int s)
    {
        GameDirector gd = GameDirector.Instance;
        EnemyManager em = EnemyManager.Instance;
        switch (s)
        {
            case C2Wake:
                if (gd != null) { gd.Paused = true; gd.SetHour(23f); }
                if (em != null) { em.autoWaves = false; em.KillAll(); }
                foreach (Volunteer v in Volunteer.Roster)
                {
                    if (v == null) continue;
                    if (v.chapter == 1 && v.role == VolunteerRole.Protos) v.SetHidden(true);
                    if (v.chapter != 2) continue;
                    v.SetHidden(false);
                    v.Peaceful = true;
                    if (v.patrol != null && v.patrol.Length > 1) { v.loopRoute = true; v.SetRoute(v.patrol, false); }
                    else v.TeleportToPost();
                }
                shpakTalkAt = -1f;
                break;
            case C2Sneak:
            {
                Volunteer sh = Shpak();
                if (sh != null && PlayerHealth.Local != null) sh.Follow(PlayerHealth.Local.transform);
                break;
            }
            case C2Fight:
            {
                raiderWaves = 0;
                Volunteer sh = Shpak();
                if (sh != null)
                {
                    sh.TeleportTo(c2Sea + new Vector3(1.5f, 2.6f, 2f), 0f);
                    sh.Peaceful = false;
                    if (PlayerHealth.Local != null) sh.Follow(PlayerHealth.Local.transform);
                }
                break;
            }
            case C2Storm:
                if (em != null) em.KillAll();
                break;
        }
    }

    void HostUpdateC2(float t)
    {
        EnemyManager em = EnemyManager.Instance;
        switch (stage)
        {
            case C2Cell:
                if (shpakTalkAt > 0f && Time.time > shpakTalkAt + 3f && currentLine == null && lineQueue.Count == 0) EnterStage(C2Sneak);
                break;
            case C2Fight:
                if (em == null) break;
                int alive = em.AliveCount;
                if (raiderWaves == 0 && t > 7f) { raiderWaves = 1; SpawnRaiders(4); }
                else if (raiderWaves == 1 && (alive == 0 || t > 70f)) { raiderWaves = 2; SpawnRaiders(5); Play("c2.fight2"); SendTalkKey(1); }
                else if (raiderWaves == 2 && alive == 0 && t > 20f) { raiderWaves = 3; SpawnRaiders(6); Play("c2.fight3"); SendTalkKey(2); }
                else if (raiderWaves == 3 && alive == 0) EnterStage(C2Storm);
                break;
        }
    }

    void SpawnRaiders(int n)
    {
        EnemyManager em = EnemyManager.Instance;
        if (em == null) return;
        for (int i = 0; i < n; i++)
        {
            // лезут с борта, где стоит их лодка (левый борт), и с кормы
            Vector3 p = c2Sea + new Vector3(-2.2f + (i % 2) * 1.2f, 2.8f, -6f + i * 2.2f);
            em.SpawnAmbush(EnemyKind.Raider, p);
        }
    }

    // Реплики боя у остальных игроков (хост шлёт номер)
    void SendTalkKey(int i)
    {
        if (!Net.Online) return;
        FastTalk(100 + i);
    }

    void FastTalk(int code)
    {
        FastBufferWriter w = Net.Writer(8);
        try { w.WriteValueSafe(code); Net.ToAllClients(MsgTalk, w); } finally { w.Dispose(); }
    }

    // Пришло от хоста: 0..99 — разговор днём, 100+ — реплика Главы 2
    void PlayTalkCode(int i)
    {
        if (i == 101) Play("c2.fight2");
        else if (i == 102) Play("c2.fight3");
        else PlayBanter(i);
    }

    // ================= Каждый кадр: у каждого =================
    void UpdateC2Local()
    {
        // двери камер поднимаются, когда Шпак вскрыл замки
        float want = stage >= C2Sneak ? 1f : 0f;
        doorOpen = Mathf.MoveTowards(doorOpen, want, Time.deltaTime * 0.8f);
        if (c2DoorPlayer != null) c2DoorPlayer.localPosition = new Vector3(c2DoorPlayer.localPosition.x, 1.3f + doorOpen * 2.4f, c2DoorPlayer.localPosition.z);
        if (c2DoorShpak != null) c2DoorShpak.localPosition = new Vector3(c2DoorShpak.localPosition.x, 1.3f + doorOpen * 2.4f, c2DoorShpak.localPosition.z);

        PlayerHealth me = PlayerHealth.Local;
        if (me == null) return;

        // упал в море — обратно на последнее безопасное место
        if (me.transform.position.y < -4f && !CinematicOn) { TeleportLocal(checkpoint); Toast("Тебя вытащило волной обратно."); }

        if (stage == C2Sneak && !CinematicOn) GuardsLook(me.transform);

        // буря: темнеет и сверкает
        float stormWant = stage == C2Fight ? Mathf.Clamp01((Time.time - stageStart) / 120f) * 0.7f + 0.2f : stage >= C2Storm ? 1f : 0f;
        storm = Mathf.MoveTowards(storm, stormWant, Time.deltaTime * 0.1f);
        ApplyStorm();
        if (storm > 0.15f && Time.time > nextLightning)
        {
            nextLightning = Time.time + Random.Range(3f, 9f) / Mathf.Max(0.3f, storm);
            flashUntil = Time.time + 0.18f;
            CombatFx.Play(CombatFx.Snd.Fall, me.transform.position + Random.onUnitSphere * 30f, 0.9f * storm, 0.35f);
        }
    }

    void ApplyStorm()
    {
        if (!stormSaved)
        {
            stormSaved = true;
            savedAmbient = RenderSettings.ambientLight;
            savedFog = RenderSettings.fogColor;
            savedFogDensity = RenderSettings.fogDensity;
        }
        float flash = Time.time < flashUntil ? 1f : 0f;
        RenderSettings.ambientLight = Color.Lerp(savedAmbient, new Color(0.05f, 0.06f, 0.08f), storm * 0.8f) + new Color(0.6f, 0.65f, 0.8f) * flash * storm;
        RenderSettings.fogColor = Color.Lerp(savedFog, new Color(0.06f, 0.07f, 0.09f), storm);
        RenderSettings.fogDensity = Mathf.Lerp(savedFogDensity, Mathf.Max(savedFogDensity, 0.02f), storm);
    }

    // Стража: видит героя в конусе перед собой, если между ними нет стены
    void GuardsLook(Transform me)
    {
        Vector3 eye = me.position + Vector3.up * 1.2f;
        foreach (Volunteer g in Volunteer.Roster)
        {
            if (g == null || g.chapter != 2 || g.role != VolunteerRole.Protos || g.IsHidden) continue;
            Vector3 gp = g.transform.position + Vector3.up * 1.6f;
            Vector3 to = eye - gp;
            float d = to.magnitude;
            bool sees = d < 13f && Vector3.Angle(g.Forward, new Vector3(to.x, 0f, to.z)) < 55f
                        && !Physics.Linecast(gp, eye, ~(1 << 2), QueryTriggerInteraction.Ignore) || d < 2.2f;
            suspicion.TryGetValue(g, out float sus);
            sus = sees ? sus + Time.deltaTime * Mathf.Lerp(2.5f, 0.6f, d / 13f) : Mathf.Max(0f, sus - Time.deltaTime * 0.4f);
            suspicion[g] = sus;
            if (sus >= 1f)
            {
                suspicion.Clear();
                Play("c2.caught");
                TeleportLocal(c2Corridor);
                Toast("Тебя заметили! Обратно в коридор темницы.");
                flashUntil = Time.time + 0.1f;
                if (Net.IsHost) { Volunteer sh = Shpak(); if (sh != null) sh.TeleportTo(c2Corridor + Vector3.right, 0f); }
                return;
            }
        }
    }

    // «?» и «!» над стражей, вспышка молнии
    void DrawC2Overlay()
    {
        if (Time.time < flashUntil && storm > 0.1f)
            Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.85f, 0.9f, 1f, 0.35f * storm));
        if (stage != C2Sneak || CinematicOn) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        foreach (var kv in suspicion)
        {
            if (kv.Key == null || kv.Value < 0.05f) continue;
            Vector3 sp = cam.WorldToScreenPoint(kv.Key.transform.position + Vector3.up * 2.4f);
            if (sp.z <= 0f) continue;
            float a = Mathf.Clamp01(kv.Value);
            Rect r = new Rect(sp.x - 16, Screen.height - sp.y - 36, 32, 32);
            Hud.Fill(r, new Color(0f, 0f, 0f, 0.5f), 16);
            GUI.Label(r, a > 0.6f ? "!" : "?", new GUIStyle(Hud.CenterBig) { normal = { textColor = Color.Lerp(new Color(1f, 0.9f, 0.3f), new Color(1f, 0.2f, 0.15f), a) } });
        }
    }

    // ================= Задания =================
    void GoalsC2(List<Goal> g)
    {
        Volunteer sh = Shpak();
        PlayerHotbar hb = LocalHotbar;
        switch (stage)
        {
            case C2Cell:
                g.Add(new Goal { text = "Поговори с соседом по камере", hint = "гоблин за решёткой справа. Подойди и нажми E",
                                 hasTarget = sh != null, target = sh != null ? sh.transform.position + Vector3.up * 1.6f : c2Cell });
                break;
            case C2Sneak:
                if (hb != null && !hb.Has(Tool.Bow)) g.Add(new Goal { text = "Забери свой лук", hint = "в караулке, налево по коридору (необязательно)" });
                g.Add(new Goal { text = "Проберись к кораблю в гавани", hint = "не попадайся страже на глаза: держись за ящиками и стенами",
                                 hasTarget = true, target = c2Gangway + Vector3.up * 2f });
                break;
            case C2Fight:
            {
                int en = EnemyManager.Instance != null ? EnemyManager.Instance.AliveCount : 0;
                g.Add(new Goal { text = "Отбейся от морских захватчиков", hint = en > 0 ? "на палубе: " + en : "сейчас полезут ещё" });
                break;
            }
            case C2Storm:
                g.Add(new Goal { text = "Держись", hint = "" });
                break;
        }
    }

    // ================= Сценки =================
    void PlayC2Wake()
    {
        Vector3 c = c2Cell;
        var k = new Cine { length = 14f, fadeIn = true, blendIn = false, blendOut = true };
        k.K(0f, () => c + new Vector3(0.5f, 0.4f, -0.5f), () => c + new Vector3(0f, 2.5f, 1f));   // смотрит в потолок — очнулся
        k.K(5f, () => c + new Vector3(0.4f, 1.2f, -0.6f), () => c + new Vector3(1f, 1.4f, 2f));
        k.K(10f, () => c + new Vector3(-1f, 1.7f, -1.2f), () => c + new Vector3(5f, 1.3f, 1f));    // повернулся — сосед за решёткой
        k.K(14f, () => c + new Vector3(0f, 1.6f, -1.5f), () => c + new Vector3(3f, 1.4f, 1.5f));
        k.C(0.8f, () => Play("c2.wake"));
        k.C(13f, () => { if (Net.IsHost && stage == C2Wake) EnterStage(C2Cell); }, true);
        PlayCinematic(k);
    }

    void PlayC2Ship()
    {
        Vector3 dock = c2ShipDock, sea = c2Sea;
        var k = new Cine { length = 14f, blendIn = true, blendOut = true };
        System.Func<Vector3> sp = () => c2Ship != null ? c2Ship.position + Vector3.up * 3f : sea;
        k.K(0f, () => c2Gangway + new Vector3(-6f, 4f, 6f), sp);
        k.K(5f, () => dock + new Vector3(-22f, 8f, -6f), sp);
        k.K(10f, () => sp() + new Vector3(-26f, 10f, 18f), sp);
        k.K(14f, () => sp() + new Vector3(-6f, 3f, -8f), sp);
        k.C(0.3f, () => Play("c2.ship"));
        k.C(12.5f, () =>
        {
            if (c2Ship != null) c2Ship.position = sea;
            TeleportLocal(sea + Vector3.up * 2.6f);
            if (Net.IsHost && stage == C2Ship) EnterStage(C2Fight);
        }, true);
        PlayCinematic(k);
        shipFrom = dock; shipTo = sea; shipStart = Time.time; shipDur = 12f;
    }
    Vector3 shipFrom, shipTo;
    float shipStart = -1f, shipDur;

    // Корабль плывёт из гавани в море (во время сценки)
    void LateUpdate()
    {
        if (c2Ship == null || shipStart < 0f) return;
        float t = Mathf.Clamp01((Time.time - shipStart) / shipDur);
        c2Ship.position = Vector3.Lerp(shipFrom, shipTo, Mathf.SmoothStep(0f, 1f, t)) + Vector3.up * Mathf.Sin(Time.time * 1.3f) * 0.15f * t;
        if (t >= 1f) shipStart = -1f;
    }

    void PlayC2Storm()
    {
        Vector3 s = c2Sea, r = c2Rock;
        var k = new Cine { length = 34f, blendIn = true, blendOut = false, fadeOut = true, waitTalk = true };
        k.K(0f, () => s + new Vector3(-14f, 9f, -14f), () => s + Vector3.up * 3f);
        k.K(7f, () => s + new Vector3(18f, 5f, -12f), () => s + Vector3.up * 5f);
        k.K(14f, () => s + new Vector3(0f, 40f, 40f), () => s);
        k.K(22f, () => r + new Vector3(-50f, 8f, 60f), () => r + Vector3.up * 25f);
        k.K(29f, () => r + new Vector3(-20f, 4f, 40f), () => r + Vector3.up * 35f);
        k.K(34f, () => r + new Vector3(0f, 16f, 70f), () => r + Vector3.up * 30f);
        k.C(0.3f, () => Play("c2.storm"));
        k.C(14f, () => { if (c2Ship != null) c2Ship.gameObject.SetActive(false); });   // корабль исчез в волнах
        k.done = () => { if (Panels.Open("chapter") || Panels.Is("chapter")) chapterOpen = true; };
        PlayCinematic(k);
    }

    void DrawChapter2()
    {
        Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.03f, 0.92f));
        float W = Mathf.Min(720f, Screen.width - 40f), H = 380f;
        Rect p = new Rect((Screen.width - W) / 2f, (Screen.height - H) / 2f, W, H);
        Hud.Fill(p, new Color(0.12f, 0.09f, 0.07f, 0.98f), 14);
        GUI.Label(new Rect(p.x, p.y + 22, W, 30), "ГЛАВА 2 ОКОНЧЕНА", Hud.CenterBig);
        GUI.Label(new Rect(p.x, p.y + 56, W, 24), "Побег с Протоса", Hud.Center);
        GUI.Label(new Rect(p.x + 40, p.y + 96, W - 80, 140),
            "Тото и гоблин Шпак бежали из темницы князя, отбили корабль у морских захватчиков и пережили шторм.\n" +
            "Волны выбросили их к безымянной скале, где когда-то спасся Моррис.\n\n" +
            "Дальше — Глава 3: ловушки скалы Офелия (в следующих версиях).", body);
        Rect b = new Rect(p.x + W / 2f - 120, p.yMax - 80, 240, 48);
        Hud.Fill(b, b.Contains(Event.current.mousePosition) ? new Color(1f, 1f, 1f, 0.25f) : new Color(1f, 1f, 1f, 0.12f), 8);
        GUI.Label(b, "В главное меню", Hud.Center);
        if (GUI.Button(b, GUIContent.none, GUIStyle.none))
        {
            chapterOpen = false;
            Panels.Close("chapter", false);
            GameDirector.ReturnToMenu();
        }
    }
}
