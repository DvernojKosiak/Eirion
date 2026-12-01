using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// СЮЖЕТ. Глава 1 «Брошенные на границе» (по лору: начало истории Тото Миссури).
//
//   0 Вступление: дирижабль Вердана везёт добровольцев к форту у Раскола (сценка с рассказчиком, Пробел — пропустить).
//   1 Высадка: отряд переговаривается; поговорить с глашатаем Вердана.
//   2 Глашатай улетает. Идём в форт.
//   3 Подготовка: найти топор и молот, брёвна, постройки, знакомство с отрядом. Готов — сказать Гедрику (ночь сразу).
//   4 Первая ночь.
//   5 День 2: свёрток глашатая у площадки (письмо Вердана). Капсула Арканы в лесу — не задание: найдёт тот, кто ищет.
//   6 Вторая ночь.
//   7 День 3: перекрыть северные ворота.
//   8 Последняя ночь: волна за волной.
//   9 Финал (сценка): корабль Протоса, солдаты спускаются по канатам, перебивают тварей — и берут выживших в плен.
//  10 Дальше — обычная оборона без конца (в режиме «Оборона» игра сразу начинается отсюда).
//
// Персонажи говорят голосом (Voice), реплики стоят в очереди и не перебивают друг друга.
// Днём добровольцы сами переговариваются между собой; в бою выкрикивают короткие фразы.
// Ещё здесь: E — поговорить/прочитать (всё, что Interactable), J — дневник с записками,
// субтитры, карточка задания слева, метка цели, сценки камерой (плавный пролёт по точкам).
// Решает хост: рассылает всем этап, счётчики заданий и где стоят добровольцы. Игроки шлют хосту события.
public partial class StoryDirector : MonoBehaviour
{
    public static StoryDirector Instance { get; private set; }
    public static bool StoryMode = true;           // выбор в меню (у хоста); остальным приходит от хоста

    public const int StIntro = 0, StLanding = 1, StToFort = 2, StPrep = 3, StNight1 = 4, StDay2 = 5,
                     StNight2 = 6, StDay3 = 7, StFinal = 8, StEnding = 9, StFree = 10;
    public const int EvTalk = 1, EvWood = 2, EvLetter = 3, EvCell = 4, EvContinue = 6, EvGate = 7, EvChapter2 = 8, EvC2 = 9;

    [Header("Сцена (ставит EirionSceneBuilder)")]
    public Airship airship;                 // дирижабль Конта
    public Airship protosShip;              // корабль Протоса (финал)
    public Vector3 padPoint = new Vector3(50f, 1.4f, -70f);       // где высаживаемся
    public Vector3 courtyard = new Vector3(0f, 4f, -24f);
    public Vector3 northGate = new Vector3(0f, 4f, 40f);
    public Vector3 capsulePos = new Vector3(-120f, 0f, 10f);
    public Vector3 letterPos = new Vector3(55f, 0.2f, -74f);
    public Vector3[] fortRoute;             // дорога добровольцев от площадки в форт
    public GameObject gateBarricade;        // брёвна в северных воротах (появляются, когда заколотили)

    [Header("Задания")]
    public int woodGoal = 10, buildGoal = 3, meetGoal = 3, gateGoal = 4;
    public float finalSeconds = 105f;

    const string MsgSync = "E.story", MsgEv = "E.storyEv", MsgTalk = "E.storyTalk";
    const float EndingLength = 70f;

    // ---- общее состояние (решает хост) ----
    bool storyOn;
    int stage = -1;
    int wood, built, gateBuilt, metMask;
    bool letter, cell;
    float finalLeft;
    // ---- только у хоста ----
    int builtBase, gateBase, finalWaves;
    float finalStart;
    bool ambush, heraldGone;
    float syncTimer, banterNext;
    int endStep;
    // ---- у каждого своё ----
    float stageStart;
    bool introPlayed, departed, endingShown, toolsGiven;
    int lastWood = -1;
    CustomMessagingManager registered;
    Interactable focus;

    // ================= Доступ для других скриптов =================
    public static bool GameRunning => Net.Online || NetworkManager.Singleton == null;
    public static int Stage => Instance != null ? Instance.stage : -1;
    public static bool StoryActive => Instance != null && Instance.storyOn && Instance.stage >= 0 && Instance.stage != StFree && Instance.stage != C2End;
    public static bool CellFound => Instance != null && Instance.cell;
    public static bool CinematicOn => Instance != null && Instance.cine != null;
    public static bool NoDamage => Instance != null && Instance.storyOn && (Instance.stage == StEnding || Instance.cine != null);   // в сценке героя не бьют

    void Awake() { Instance = this; }

    void Start()
    {
        if (GameDirector.Instance != null)
        {
            GameDirector.Instance.NightStarted += OnNight;
            GameDirector.Instance.DayStarted += OnDay;
        }
        Volunteer.Died += OnVolunteerDied;
        if (airship != null) airship.Dock();
        if (protosShip != null) protosShip.Hide();
    }

    void OnDestroy()
    {
        Volunteer.Died -= OnVolunteerDied;
        if (Instance == this) Instance = null;
    }

    static bool IsSquad(Volunteer v) => v != null && v.chapter == 1 && (v.role == VolunteerRole.Fighter || v.role == VolunteerRole.Archer || v.role == VolunteerRole.Veteran || v.role == VolunteerRole.Smith);

    static Volunteer FindRole(VolunteerRole r)
    {
        foreach (Volunteer v in Volunteer.Roster) if (v != null && v.role == r) return v;
        return null;
    }

    // Кому докладывать о готовности: Гедрику, а если он погиб — любому живому из отряда
    static Volunteer Leader()
    {
        Volunteer g = FindRole(VolunteerRole.Veteran);
        if (g != null && !g.IsDead) return g;
        foreach (Volunteer v in Volunteer.Roster)
            if (IsSquad(v) && !v.IsDead) return v;
        return null;
    }

    static int SquadTotal
    {
        get { int n = 0; foreach (Volunteer v in Volunteer.Roster) if (IsSquad(v)) n++; return n; }
    }

    static int SquadAlive
    {
        get { int n = 0; foreach (Volunteer v in Volunteer.Roster) if (IsSquad(v) && !v.IsDead) n++; return n; }
    }

    int MetCount
    {
        get
        {
            int n = 0;
            foreach (Volunteer v in Volunteer.Roster)
                if (IsSquad(v) && (metMask & (1 << v.npcId)) != 0) n++;
            return n;
        }
    }

    static PlayerHotbar LocalHotbar => PlayerHealth.Local != null ? PlayerHealth.Local.GetComponent<PlayerHotbar>() : null;

    // Осмотреть форт: три места (стройка больше не обязательна)
    static readonly Vector3[] FortSpots = { new Vector3(-16f, 4f, 9f), new Vector3(-26f, 4f, 22f), new Vector3(0f, 4f, 38f) };
    static readonly string[] FortSpotNames = { "донжон с кристаллом", "колодец", "северные ворота" };
    int Visited { get { int n = 0; for (int i = 0; i < FortSpots.Length; i++) if ((built & (1 << i)) != 0) n++; return n; } }
    bool PrepDone => Visited >= FortSpots.Length && MetCount >= meetGoal;
    bool Day2Done => letter;
    bool Day3Done => gateBuilt >= gateGoal;

    // =====================================================================
    //                              СЦЕНАРИЙ
    // Пары «кто — что говорит». «Старший» — Гедрик, а если он погиб, тот, кто за старшего.
    // =====================================================================
    const string Lead = "Старший", Narr = "Рассказчик";

    static readonly Dictionary<string, string[]> Script = new Dictionary<string, string[]>
    {
        { "intro", new[] {
            Narr, "Эйрион. Планета, расколотая выстрелом Чёрного Деструктора.",
            Narr, "На востоке Торна зияет Раскол. Каждую ночь из него выходят твари.",
            Narr, "Король Вердан объявил набор: отстроить брошенную крепость у самого разлома. Строителям обещали серебро и дорогу домой.",
            Narr, "Тото Миссури, строитель из Густода, записался одним из первых.",
            "Йоста", "Это и есть крепость? Она же вся развалена...",
        } },
        { "landing", new[] {
            "Йоста", "Там, на востоке... Это дым? Или тучи?",
            "Гедрик", "Не знаю, парень. И знать не хочу. Не смотри туда.",
            "Брам", "Глашатай машет. Тото, сходи узнай, что от нас хотят.",
        } },
        { "herald", new[] {
            "Глашатай Вердана", "Строители! Именем короля Вердана эта крепость отныне ваша.",
            "Глашатай Вердана", "Отстройте стены. Инструмент найдёте в форте, его оставили прошлые артели.",
            "Глашатай Вердана", "Дирижабль вернётся за вами, когда работа будет окончена.",
            "Йоста", "А если на нас нападут? Мы же не солдаты!",
            "Глашатай Вердана", "Оружие вам выдано. Да хранит вас Щит.",
        } },
        { "tofort", new[] {
            "Ульф", "Он даже трап не убрал. Торопится, будто за ним гонятся.",
            "Мира", "Прошлые артели... Значит, тут уже кто-то был. Где они?",
            "Гедрик", "Хватит. Пошли, пока светло. Дорога ведёт к южным воротам.",
        } },
        { "prep", new[] {
            "Ульф", "Ворота выбиты. Стены в дырах. Это не ремонт, это всё заново строить.",
            "Сив", "Тут кровь на камнях. Старая. Много.",
            "Гедрик", "Ничего не трогать, ни о чём не думать. Работаем. Топоры у костра, молот у верстака.",
            "Гедрик", "Тото, обойди форт, глянь, что уцелело. И с ребятами поговори, они боятся.",
        } },
        { "night1", new[] {
            "Мира", "Там! У дороги! Что-то бежит сюда!",
            "Йоста", "Это что?.. Это что такое?!",
            "Гедрик", "Не стоять! Берите что есть в руки! Держитесь вместе!",
        } },
        { "day2", new[] {
            "Йоста", "Мы живы? Мы правда живы?",
            "Гедрик", "Живы. Пока что.",
            "Брам", "Я ударил одну молотом. А она встала. Встала, Гедрик!",
            "Сив", "Ночью над лесом на западе что-то упало. С огнём, как звезда.",
            "Гедрик", "Никто туда не ходит. Нам бы стены удержать.",
            "Ульф", "Тото, у площадки дирижабля глашатай что-то обронил. Свёрток с печатью. Глянь, вдруг там помощь.",
        } },
        { "letter", new[] {
            "Тото", "Добровольцев у Раскола не забирать. Дирижабль за ними не присылать. Вердан.",
            "Йоста", "Нет... Нет, это ошибка. Они не могли.",
            "Гедрик", "Могли. Мы для них просто руки. Дешёвые руки.",
            "Мира", "Значит, брат тоже ждал этот дирижабль.",
            "Брам", "Тогда держим стены для себя. Больше некому.",
        } },
        { "cell", new[] {
            "Тото", "Эта штука гудит в руке. Тёплая. Кажется, она подходит к оружию чужаков.",
        } },
        { "night2", new[] {
            "Сив", "Их больше, чем вчера! Гораздо больше!",
            "Ульф", "Одни плюются чем-то! Не подходите к зелёным!",
            "Гедрик", "Ближе к стене! Спина к спине!",
        } },
        { "dragon", new[] {
            "Йоста", "Что это над лесом?! Оно летит! Оно летит сюда!",
            "Мира", "Прячьтесь! Под крышу! Все под крышу!",
        } },
        { "day3", new[] {
            "Гедрик", "Ночью будет хуже. Я слышал, как оно ревело в Расколе. Что-то большое.",
            "Мира", "А если не удержим?",
            "Гедрик", "Тогда... Не знаю, девочка. Тото, помоги заколотить северные ворота. Брёвна там уже лежат.",
        } },
        { "final", new[] {
            "Йоста", "Я не могу... Я не могу, у меня ноги не идут...",
            "Брам", "Можешь. Встань рядом со мной. Просто стой рядом.",
            "Гедрик", "Не разбегаться! Кто побежит, того поодиночке и сожрут!",
        } },
        { "ending", new[] {
            Narr, "К рассвету от артели почти никого не осталось. И тогда из тумана вышел корабль под знамёнами Протоса.",
            "Капитан Протоса", "Вниз! Перебить тварей. Людей не трогать, они ещё пригодятся.",
        } },
        { "ending2", new[] {
            "Капитан Протоса", "Чисто. Кто здесь главный?",
            Lead, "Мы строители... Спасибо. Если бы не вы...",
            "Капитан Протоса", "Не благодари. По закону князя весь Торн — беглые рабы Протоса. Бросить оружие.",
            "Брам", "Мы люди короля Вердана! Нас прислал Конт!",
            "Капитан Протоса", "Ваш король сам отдал нам эту границу. Вместе со всеми, кто на ней стоит.",
            "Тото", "Он знал. Он всё знал, когда сажал нас на дирижабль.",
            "Капитан Протоса", "Заковать. Всех, кто дышит.",
        } },
        { "ending3", new[] {
            Narr, "Тото Миссури увозили на Протос. Он смотрел на Раскол и думал об одном.",
            Narr, "Вердан ответит за всех, кого бросил у разлома.",
        } },
        // ответы на E (по этапам)
        { "q.herald.later", new[] { "Глашатай Вердана", "Не задерживай меня, доброволец. Дирижабль ждать не будет." } },
        { "q.night.lead", new[] { Lead, "Не сейчас, Тото! Бей их!" } },
        { "q.night", new[] { "", "Тото, помоги! Они везде!" } },
        { "q.landing", new[] { Lead, "Сначала послушай глашатая. Вон он, у дирижабля." } },
        { "q.tofort", new[] { Lead, "Идём в форт, пока светло. Не отставай." } },
        { "q.prep.done", new[] { Lead, "Хорошо сделано. Солнце садится... Давай встретим ночь вместе." } },
        { "q.prep", new[] { Lead, "Сначала обойди форт и поговори с ребятами, им страшно. Потом приходи." } },
        { "q.day2.done", new[] { Lead, "Значит, никто за нами не прилетит. Ладно. Готовимся к ночи." } },
        { "q.day2", new[] { Lead, "Глянь свёрток у площадки дирижабля. Вдруг там хорошие вести." } },
        { "q.day3.done", new[] { Lead, "Ворота закрыты. Больше ничего не успеем. Держись рядом, Тото." } },
        { "q.day3", new[] { Lead, "Заколоти северные ворота. Брёвна лежат прямо у створок." } },
        { "dead", new[] { Lead, "Нет! Нет... Не смотрите! Не останавливайтесь!" } },
    };

    // Разговоры между собой (днём, сами по себе)
    static readonly string[][] Banter =
    {
        new[] { "Брам", "Ульф, ты слышал ночью? Будто кто-то ходил по стене.", "Ульф", "Слышал. Я думал, это ты.", "Брам", "Я не вставал." },
        new[] { "Йоста", "Гедрик, а ты раньше дрался с кем-нибудь?", "Гедрик", "С соседом за межу. Сорок лет назад. Он победил.", "Йоста", "Это не очень помогает.", "Гедрик", "Знаю, парень." },
        new[] { "Мира", "Сив, сколько у тебя стрел?", "Сив", "Двадцать. Я считала три раза.", "Мира", "У меня пятнадцать. Давай не мазать." },
        new[] { "Ульф", "Я нашёл в подвале чужие сапоги. Хорошие. Почти новые.", "Брам", "Не надевай.", "Ульф", "Почему?", "Брам", "Просто не надевай." },
        new[] { "Йоста", "Мира, научишь меня стрелять?", "Мира", "Научу. Если доживём до утра." },
        new[] { "Брам", "Клинки тут дрянь. Мягкое железо, гнётся.", "Гедрик", "Самое дешёвое, что было на складе. Как и мы.", "Брам", "Не говори так." },
        new[] { "Сив", "Слышишь? Ветер с востока. Пахнет гарью.", "Йоста", "Перестань. Пожалуйста.", "Сив", "Прости." },
        new[] { "Ульф", "Брам, если выберемся, что первым делом сделаешь?", "Брам", "Сяду у озера в Густоде. И неделю не возьму в руки молот.", "Ульф", "А я жене скажу, что она была права.", "Брам", "Вот это подвиг." },
        new[] { "Мира", "Гедрик, мой брат был во втором отряде. Как думаешь, они ушли?", "Гедрик", "Думаю, ушли, девочка. Наверняка ушли.", "Мира", "Ты плохо врёшь." },
    };

    // Короткие выкрики в бою
    static readonly string[] BarkFight = { "Мама...", "Оно лезет!", "Бей его, бей!", "Слева! Слева!", "Я не умею!", "Тото, помоги!", "Уйди! Уйди!", "Держитесь вместе!" };
    static readonly string[] BarkArcher = { "Попала? Я попала!", "Не берёт! Его стрела не берёт!", "Отойдите, я стреляю!", "Их слишком много!" };
    static readonly string[] BarkProtos = { "За князя!", "Щиты!", "Добить!" };

    // Все реплики — озвучить заранее
    void PrepareVoices()
    {
        var list = new List<KeyValuePair<string, string>>();
        var leads = new List<string>();
        foreach (Volunteer v in Volunteer.Roster) if (IsSquad(v)) leads.Add(v.displayName);
        System.Action<string, string> add = (who, text) =>
        {
            if (who == Lead) foreach (string n in leads) list.Add(new KeyValuePair<string, string>(n, text));
            else list.Add(new KeyValuePair<string, string>(who, text));
        };
        // сначала то, что прозвучит первым
        foreach (string key in new[] { "intro", "landing", "herald", "tofort", "prep" })
            for (int i = 0; i + 1 < Script[key].Length; i += 2) add(Script[key][i], Script[key][i + 1]);
        foreach (var kv in Script)
            for (int i = 0; i + 1 < kv.Value.Length; i += 2)
            {
                if (kv.Value[i] == "") foreach (string n in leads) add(n, kv.Value[i + 1]);
                else add(kv.Value[i], kv.Value[i + 1]);
            }
        foreach (string[] b in Banter) for (int i = 0; i + 1 < b.Length; i += 2) add(b[i], b[i + 1]);
        foreach (Volunteer v in Volunteer.Roster)
        {
            if (v == null) continue;
            if (v.lines != null) foreach (string l in v.lines) add(v.displayName, l);
            string[] barks = v.role == VolunteerRole.Archer ? BarkArcher : v.role == VolunteerRole.Protos ? BarkProtos : BarkFight;
            if (v.role != VolunteerRole.Herald && v.chapter == 1) foreach (string l in barks) add(v.displayName, l);
            if (IsSquad(v)) foreach (string l in BarkPanic) add(v.displayName, l);
        }
        foreach (var kv in ScriptC2) for (int i = 0; i + 1 < kv.Value.Length; i += 2) add(kv.Value[i], kv.Value[i + 1]);
        Voice.Prepare(list);
    }

    // Сыграть разговор по сценарию (у каждого игрока свой, звучит сразу у всех)
    void Play(string key, bool nearOnly = false)
    {
        if (!Script.TryGetValue(key, out string[] s) && !ScriptC2.TryGetValue(key, out s)) return;
        PlayPairs(s, nearOnly);
    }

    void PlayPairs(string[] s, bool nearOnly)
    {
        for (int i = 0; i + 1 < s.Length; i += 2)
        {
            string who = s[i];
            if (who == Lead)
            {
                Volunteer l = Leader();
                if (l == null) continue;
                who = l.displayName;
            }
            Volunteer v = Volunteer.FindByName(who);
            if (v != null && v.IsDead) continue;   // погибшие молчат
            Say(who, s[i + 1], nearOnly);
        }
    }

    // ================= Каждый кадр =================
    void Update()
    {
        Net.EnsureRegistered(ref registered, Register);
        if (!GameRunning) return;
        if (GameDirector.Instance != null && GameDirector.Instance.IsOver)
        {
            if (CinematicOn) EndCinematic(false);
            return;
        }

        // Хост начинает, как только появился свой игрок
        if (stage < 0 && Net.IsHost && PlayerHealth.Local != null) Begin();

        UpdateCinematic();
        UpdateSubtitles();
        LocalInput();
        TrackWood();

        if (stage == StToFort && !departed && Time.time - stageStart > 20f && airship != null)
        {
            departed = true;
            airship.Depart(35f);
        }
        if (stage >= 0 && !storyOn && !toolsGiven && LocalHotbar != null) { toolsGiven = true; LocalHotbar.GiveAllBasic(); }

        if (storyOn && !dragonShown && stage >= StNight1 && stage < StEnding && !CinematicOn && Time.frameCount % 15 == 0)
            foreach (Enemy e in Enemy.All)
                if (e != null && e.kind == EnemyKind.Dragon && e.Health > 0f && Vector3.Distance(e.transform.position, northGate) < 130f)
                { dragonShown = true; PlayDragon(e); break; }

        if (gateBarricade != null)
        {
            bool shut = storyOn && gateBuilt >= gateGoal && stage >= StDay3 && stage <= StFree;
            if (gateBarricade.activeSelf != shut)
            {
                gateBarricade.SetActive(shut);
                if (shut) CombatFx.Play(CombatFx.Snd.Clang, northGate, 0.8f, 0.8f);
            }
        }
        if (stage >= C2Wake) UpdateC2Local();

        if (Net.IsHost && stage >= 0) HostUpdate();
    }
    bool dragonShown, night2Dragon;

    void Begin()
    {
        storyOn = StoryMode;
        if (EnemyManager.Instance != null) EnemyManager.Instance.autoWaves = !storyOn;
        if (storyOn && GameDirector.Instance != null) GameDirector.Instance.dayRealSeconds = 600f;
        PrepareVoices();
        EnterStage(!storyOn ? StFree : StartChapter == 2 ? C2Wake : StIntro);
    }

    // ================= Смена этапа =================
    void EnterStage(int s)
    {
        if (s == stage) return;
        stage = s;
        stageStart = Time.time;
        EnterLocal(s);
        if (Net.IsHost) EnterHost(s);
        syncTimer = 0f;
    }

    // То, что видит и слышит каждый игрок
    void EnterLocal(int s)
    {
        if (airship != null)
        {
            if (s <= StLanding) { if (s != StIntro) airship.Dock(); }
            else if (s == StFree && !storyOn) airship.Dock();
            else if (s != StToFort) airship.Hide();
        }
        if (s != StToFort) departed = s > StToFort;

        switch (s)
        {
            case StIntro:
                if (!introPlayed) PlayIntro();
                break;
            case StLanding:
                if (!introPlayed) { introPlayed = true; TeleportLocal(padPoint); }
                Play("landing");
                break;
            case StToFort: Play("tofort"); break;
            case StPrep: PlayFortArrival(); break;
            case StNight1: PlayNightfall("night1"); break;
            case StDay2: Play("day2"); break;
            case StNight2: PlayNightfall("night2"); break;
            case StDay3: Play("day3"); break;
            case StFinal: PlayNightfall("final"); break;
            case StEnding:
                if (!endingShown) PlayEnding();
                break;
            case StFree:
                if (storyOn) Toast("Оборона без конца: ночью набег, на рассвете подкрепление.");
                if (storyOn && endingShown && protosShip != null) protosShip.Depart(30f);
                break;
            default:
                if (s >= C2Wake) EnterLocalC2(s);
                break;
        }
    }

    // Только хост: добровольцы, набеги, время
    void EnterHost(int s)
    {
        GameDirector gd = GameDirector.Instance;
        EnemyManager em = EnemyManager.Instance;
        switch (s)
        {
            case StIntro:
                if (gd != null) gd.Paused = true;
                foreach (Volunteer v in Volunteer.Roster) if (v != null && v.chapter == 1 && v.role != VolunteerRole.Protos) v.SetHidden(true);   // все ещё на борту
                break;
            case StLanding:
                if (gd != null) gd.Paused = true;
                foreach (Volunteer v in Volunteer.Roster) if (v != null && v.chapter == 1 && v.role != VolunteerRole.Protos) v.SetHidden(false);
                break;
            case StToFort:
                if (gd != null) gd.Paused = false;
                foreach (Volunteer v in Volunteer.Roster)
                {
                    if (!IsSquad(v)) continue;
                    var pts = new List<Vector3>();
                    if (fortRoute != null) pts.AddRange(fortRoute);
                    pts.Add(v.post);
                    v.SetRoute(pts.ToArray(), true);
                }
                {
                    Volunteer h = FindRole(VolunteerRole.Herald);
                    if (h != null && airship != null) h.SetRoute(new[] { new Vector3(airship.dock.x, h.transform.position.y, airship.dock.z + 4f) }, false);
                }
                banterNext = Time.time + 60f;
                break;
            case StPrep:
                built = 0; wood = 0;
                break;
            case StNight1:
                GuardAll();
                if (em != null) em.SpawnCustomWave(5, 0, 0, 0);
                break;
            case StDay2:
                banterNext = Time.time + 50f;
                break;
            case StNight2:
                GuardAll();
                if (em != null) em.SpawnCustomWave(6, 4, 2, 0);
                break;
            case StDay3:
                gateBuilt = 0;
                banterNext = Time.time + 50f;
                break;
            case StFinal:
                GuardAll();
                finalStart = Time.time; finalWaves = 0;
                break;
            case StEnding:
                if (gd != null) gd.Paused = true;
                endStep = 0;
                // последний прорыв: твари уже во дворе
                if (em != null)
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 at = courtyard + Quaternion.Euler(0f, i * 45f + 10f, 0f) * Vector3.forward * 13f + Vector3.up * 0.3f;
                        em.SpawnAmbush(i % 3 == 0 ? EnemyKind.Runner : EnemyKind.Crawler, at);
                    }
                break;
            case StFree:
                if (gd != null) gd.Paused = false;
                if (em != null) em.autoWaves = true;
                foreach (Volunteer v in Volunteer.Roster)
                {
                    if (v == null) continue;
                    v.Peaceful = false;
                    if (v.chapter != 1) continue;
                    if (v.role == VolunteerRole.Protos) v.SetHidden(true);
                    else if (!storyOn)
                    {
                        if (v.role == VolunteerRole.Herald) v.SetHidden(true);
                        else v.TeleportToPost();
                    }
                }
                break;
            default:
                if (s >= C2Wake) EnterHostC2(s);
                break;
        }
    }

    void GuardAll()
    {
        foreach (Volunteer v in Volunteer.Roster)
        {
            if (!IsSquad(v) || v.IsDead) continue;
            if (Vector3.Distance(v.transform.position, v.post) > 60f) v.TeleportToPost();
            else v.Guard();
        }
    }

    void HostUpdate()
    {
        switch (stage)
        {
            case StToFort:
                if (!heraldGone && Time.time - stageStart > 20f)
                {
                    heraldGone = true;
                    Volunteer h = FindRole(VolunteerRole.Herald);
                    if (h != null) h.SetHidden(true);
                }
                foreach (Transform p in Players())
                {
                    Vector3 q = p.position;
                    if (Mathf.Abs(q.x) < 44f && q.z > -44f && q.z < 44f && q.y > 3f) { EnterStage(StPrep); break; }
                }
                break;
            case StPrep:
                foreach (Transform pl in Players())
                    for (int i = 0; i < FortSpots.Length; i++)
                        if ((built & (1 << i)) == 0 && Vector3.Distance(pl.position, FortSpots[i]) < 7f) { built |= 1 << i; syncTimer = 0f; }
                break;
            case StDay2:
                // капсула — не задание; но кто к ней подойдёт, того встретят твари, привлечённые огнём
                if (!ambush)
                    foreach (Transform p in Players())
                        if (Vector3.Distance(p.position, capsulePos) < 35f)
                        {
                            ambush = true;
                            EnemyManager em = EnemyManager.Instance;
                            if (em != null)
                                for (int i = 0; i < 4; i++)
                                {
                                    float a = i * 90f + 30f;
                                    Vector3 at = capsulePos + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 12f + Vector3.up * 0.2f;
                                    em.SpawnAmbush(i == 0 ? EnemyKind.Runner : EnemyKind.Crawler, at);
                                }
                            break;
                        }
                break;
            case StNight2:
                // во вторую ночь из-за леса впервые прилетает дракон
                if (!night2Dragon && Time.time - stageStart > 25f && EnemyManager.Instance != null) { night2Dragon = true; EnemyManager.Instance.SpawnDragon(); }
                break;
            case StFinal:
            {
                float t = Time.time - finalStart;
                EnemyManager em = EnemyManager.Instance;
                if (em != null)
                {
                    if (finalWaves == 0 && t >= 0f) { finalWaves = 1; em.SpawnCustomWave(6, 4, 2, 1); }
                    if (finalWaves == 1 && t >= 35f) { finalWaves = 2; em.SpawnCustomWave(6, 5, 3, 1); em.SpawnDragon(); }
                    if (finalWaves == 2 && t >= 70f) { finalWaves = 3; em.SpawnCustomWave(8, 6, 3, 2); }
                }
                finalLeft = Mathf.Max(0f, finalSeconds - t);
                if (t >= finalSeconds) EnterStage(StEnding);
                break;
            }
            case StEnding:
                HostEnding(Time.time - stageStart);
                break;
            default:
                if (stage >= C2Wake) HostUpdateC2(Time.time - stageStart);
                break;
        }
        HostBanter();

        syncTimer -= Time.deltaTime;
        if (syncTimer <= 0f) { syncTimer = 0.1f; SendSync(); }
    }

    // ================= Разговоры между собой (хост выбирает, звучит у всех) =================
    void HostBanter()
    {
        bool day = stage == StToFort || stage == StPrep || stage == StDay2 || stage == StDay3 || (stage == StFree && storyOn);
        if (!day || GameDirector.Instance == null || GameDirector.Instance.IsNight) return;
        if (Time.time < banterNext || CinematicOn || currentLine != null || lineQueue.Count > 0) return;
        if (EnemyManager.Instance != null && EnemyManager.Instance.AliveCount > 0) { banterNext = Time.time + 10f; return; }
        banterNext = Time.time + Random.Range(45f, 80f);
        int start = Random.Range(0, Banter.Length);
        for (int k = 0; k < Banter.Length; k++)
        {
            int i = (start + k + banterLast + 1) % Banter.Length;
            if (i == banterLast) continue;
            if (!BanterOk(Banter[i])) continue;
            banterLast = i;
            PlayBanter(i);
            if (Net.Online)
            {
                FastBufferWriter w = Net.Writer(8);
                try { w.WriteValueSafe(i); Net.ToAllClients(MsgTalk, w); } finally { w.Dispose(); }
            }
            return;
        }
    }
    int banterLast = -1;

    static bool BanterOk(string[] b)
    {
        for (int i = 0; i < b.Length; i += 2)
        {
            Volunteer v = Volunteer.FindByName(b[i]);
            if (v == null || v.IsDead || v.IsHidden) return false;
        }
        return true;
    }

    void PlayBanter(int i)
    {
        if (i < 0 || i >= Banter.Length) return;
        PlayPairs(Banter[i], true);
    }

    // Выкрик в бою (зовёт доброволец, когда замахивается)
    static float barkReady;
    static string barkText;
    static Volunteer barkWho;
    static float barkUntil;

    static readonly string[] BarkPanic = { "Помогите! Кто-нибудь!", "Я не могу! Не могу!", "Оно меня достало!", "Тото! Тото, сюда!" };

    public static void Bark(Volunteer v) => Bark(v, false);

    public static void Bark(Volunteer v, bool panic)
    {
        if (Instance == null || v == null || v.IsDead || v.IsHidden) return;
        if (Time.time < barkReady && !panic) return;
        if (Instance.currentLine != null) return;   // не перебиваем разговор
        string[] pool = panic ? BarkPanic : v.role == VolunteerRole.Archer ? BarkArcher : v.role == VolunteerRole.Protos ? BarkProtos : BarkFight;
        string line = pool[Random.Range(0, pool.Length)];
        barkReady = Time.time + 6f + Random.value * 4f;
        float d = Voice.Speak(v.displayName, line, v.transform);
        barkText = line;
        barkWho = v;
        barkUntil = Time.time + (d > 0f ? d + 0.3f : 1.8f);
    }

    void OnNight()
    {
        if (!Net.IsHost) return;
        if (stage == StLanding || stage == StToFort || stage == StPrep) EnterStage(StNight1);
        else if (stage == StDay2) EnterStage(StNight2);
        else if (stage == StDay3) EnterStage(StFinal);
    }

    void OnDay()
    {
        if (!Net.IsHost) return;
        if (stage == StNight1) EnterStage(StDay2);
        else if (stage == StNight2) EnterStage(StDay3);
        else if (stage == StFree)
        {
            // подкрепление: погибшие снова в строю
            foreach (Volunteer v in Volunteer.Roster)
                if (IsSquad(v) && v.IsDead) { v.Revive(); v.TeleportToPost(); }
        }
    }

    void OnVolunteerDied(Volunteer v)
    {
        if (!IsSquad(v)) return;
        Toast(v.displayName + " погиб.");
        if (storyOn && stage < StEnding && v.role != VolunteerRole.Veteran && Random.value < 0.6f) Play("dead");
    }

    // ================= Финал (хост двигает людей, у всех идёт сценка) =================
    void HostEnding(float t)
    {
        if (endStep == 0 && t >= 9f)
        {
            endStep = 1;
            Vector3 ship = protosShip != null ? protosShip.Position : courtyard + Vector3.up * 18f;
            int n = 0;
            foreach (Volunteer v in Volunteer.Roster)
            {
                if (v == null || v.role != VolunteerRole.Protos || v.chapter != 1) continue;
                float a = n * 60f;
                Vector3 land = courtyard + Quaternion.Euler(0f, a, 0f) * Vector3.forward * (4f + (n % 2) * 3f);
                Vector3 from = new Vector3(land.x * 0.4f + ship.x * 0.6f, ship.y - 2f, land.z * 0.4f + ship.z * 0.6f);
                v.Peaceful = false;
                v.Descend(from, land, 3f + n * 0.5f);
                n++;
            }
        }
        if (endStep == 1 && t >= 31f)
        {
            endStep = 2;
            if (EnemyManager.Instance != null) EnemyManager.Instance.KillAll();
            // выжившие — в середину двора, солдаты Протоса — кольцом вокруг
            int k = 0;
            foreach (Volunteer v in Volunteer.Roster)
            {
                if (!IsSquad(v) || v.IsDead) continue;
                v.Peaceful = true;
                Vector3 p = courtyard + Quaternion.Euler(0f, k * 55f + 20f, 0f) * Vector3.forward * 2.2f;
                v.TeleportTo(p, k * 55f + 200f);
                v.post = p; v.postYaw = k * 55f + 200f; v.Guard();
                k++;
            }
            int n = 0;
            foreach (Volunteer v in Volunteer.Roster)
            {
                if (v == null || v.role != VolunteerRole.Protos || v.chapter != 1) continue;
                v.Peaceful = true;
                float a = n * 60f + 30f;
                v.post = courtyard + Quaternion.Euler(0f, a, 0f) * Vector3.forward * 6.5f;
                v.postYaw = a + 180f;
                v.Guard();
                n++;
            }
        }
    }

    // ================= События от игроков =================
    public static void SendEvent(int code, int arg)
    {
        if (Instance == null) return;
        if (Net.IsHost) { Instance.HandleEvent(code, arg); return; }
        FastBufferWriter w = Net.Writer(16);
        try { w.WriteValueSafe(code); w.WriteValueSafe(arg); Net.ToHost(MsgEv, w); } finally { w.Dispose(); }
    }

    void HandleEvent(int code, int arg)
    {
        switch (code)
        {
            case EvTalk:
            {
                Volunteer v = Volunteer.FindById(arg);
                if (v == null) break;
                if (v.role != VolunteerRole.Herald) metMask |= 1 << v.npcId;
                if (v.role == VolunteerRole.Herald && stage == StLanding) EnterStage(StToFort);
                if (v.role == VolunteerRole.Goblin && stage == C2Cell && shpakTalkAt < 0f) shpakTalkAt = Time.time;
                if (v == Leader() &&
                    ((stage == StPrep && PrepDone) || (stage == StDay2 && Day2Done) || (stage == StDay3 && Day3Done)))
                    if (GameDirector.Instance != null) GameDirector.Instance.SkipToDusk();
                break;
            }
            case EvWood: if (stage == StPrep) wood += Mathf.Max(0, arg); break;
            case EvLetter: letter = true; break;
            case EvCell: cell = true; break;
            case EvContinue: if (stage == StEnding) EnterStage(StFree); break;
            case EvGate: if (stage == StDay3) gateBuilt = gateGoal; break;
            case EvChapter2: if (stage == StEnding || stage == StFree) EnterStage(C2Wake); break;
            case EvC2: HandleC2Event(arg); break;
        }
        syncTimer = 0f;
    }

    // ================= Сеть =================
    void SendSync()
    {
        if (!Net.Online) return;
        var list = Volunteer.Roster;
        FastBufferWriter w = Net.Writer(128 + list.Count * 48);
        try
        {
            w.WriteValueSafe(storyOn); w.WriteValueSafe(stage);
            w.WriteValueSafe(wood); w.WriteValueSafe(built); w.WriteValueSafe(gateBuilt); w.WriteValueSafe(metMask);
            w.WriteValueSafe(letter); w.WriteValueSafe(cell); w.WriteValueSafe(finalLeft);
            w.WriteValueSafe(list.Count);
            foreach (Volunteer v in list)
            {
                w.WriteValueSafe(v.npcId); w.WriteValueSafe(v.transform.position); w.WriteValueSafe(v.transform.eulerAngles.y);
                w.WriteValueSafe(v.HealthFraction); w.WriteValueSafe(v.IsDead); w.WriteValueSafe(v.IsHidden); w.WriteValueSafe(v.Anim);
            }
            Net.ToAllClients(MsgSync, w);
        }
        finally { w.Dispose(); }
    }

    void Register(CustomMessagingManager cmm)
    {
        cmm.RegisterNamedMessageHandler(MsgSync, (sender, r) =>
        {
            r.ReadValueSafe(out bool on); r.ReadValueSafe(out int st);
            r.ReadValueSafe(out int wd); r.ReadValueSafe(out int bl); r.ReadValueSafe(out int gb); r.ReadValueSafe(out int mm);
            r.ReadValueSafe(out bool lt); r.ReadValueSafe(out bool cl); r.ReadValueSafe(out float fl);
            r.ReadValueSafe(out int n);
            for (int i = 0; i < n; i++)
            {
                r.ReadValueSafe(out int id); r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out float yaw);
                r.ReadValueSafe(out float hp); r.ReadValueSafe(out bool dead); r.ReadValueSafe(out bool hidden); r.ReadValueSafe(out int anim);
                if (Net.IsHost) continue;
                Volunteer v = Volunteer.FindById(id);
                if (v != null) v.NetApply(pos, yaw, hp, dead, hidden, anim);
            }
            if (Net.IsHost) return;
            if (stage < 0)
            {
                storyOn = on;
                PrepareVoices();
                if (on && GameDirector.Instance != null) GameDirector.Instance.dayRealSeconds = 600f;
            }
            wood = wd; built = bl; gateBuilt = gb; metMask = mm; letter = lt; cell = cl; finalLeft = fl;
            if (st != stage) EnterStage(st);
        });
        cmm.RegisterNamedMessageHandler(MsgTalk, (sender, r) =>
        {
            r.ReadValueSafe(out int i);
            if (!Net.IsHost) PlayTalkCode(i);
        });
        cmm.RegisterNamedMessageHandler(MsgEv, (sender, r) =>
        {
            r.ReadValueSafe(out int code); r.ReadValueSafe(out int arg);
            if (Net.IsHost) HandleEvent(code, arg);
        });
    }


    // ================= Брёвна: считаем, сколько нарубил сам игрок =================
    void TrackWood()
    {
        PlayerHealth me = PlayerHealth.Local;
        Inventory inv = me != null ? me.GetComponent<Inventory>() : null;
        if (inv == null) return;
        int c = inv.Count(ResourceType.Wood);
        if (lastWood >= 0 && c > lastWood && stage == StPrep) SendEvent(EvWood, c - lastWood);
        lastWood = c;
    }

    // ================= Разговор с персонажем (E) =================
    public static void TalkTo(Volunteer v)
    {
        StoryDirector d = Instance;
        if (d == null || v == null) return;
        if (d.currentLine != null && d.currentLine.who == v.displayName) return;   // уже говорит
        string key = d.QuestKey(v);
        if (key == "q.night") d.Say(v.displayName, Script[key][1]);
        else if (key != null) d.Play(key);
        else d.Say(v.displayName, v.NextLine());
        SendEvent(EvTalk, v.npcId);
    }

    string QuestKey(Volunteer v)
    {
        if (v.chapter == 2) return C2QuestKey(v);
        bool night = stage == StNight1 || stage == StNight2 || stage == StFinal;
        if (v.role == VolunteerRole.Herald) return stage == StLanding ? "herald" : "q.herald.later";
        if (night && storyOn) return v == Leader() ? "q.night.lead" : "q.night";
        if (v != Leader() || !storyOn) return null;
        switch (stage)
        {
            case StLanding: return "q.landing";
            case StToFort: return "q.tofort";
            case StPrep: return PrepDone ? "q.prep.done" : "q.prep";
            case StDay2: return Day2Done ? "q.day2.done" : "q.day2";
            case StDay3: return Day3Done ? "q.day3.done" : "q.day3";
        }
        return null;
    }

    // ================= Записки =================
    public static void ShowNote(int id)
    {
        StoryDirector d = Instance;
        if (d == null) return;
        if (d.noteOpen < 0 && Panels.Open("note")) { d.noteOpen = id; d.noteFrame = Time.frameCount; d.noteScroll = Vector2.zero; }
        else Toast("Записка в дневнике (J): " + LoreBook.Entries[id].title);
    }

    void CloseNote()
    {
        int id = noteOpen;
        noteOpen = -1;
        Panels.Close("note", true);
        // после письма Вердана — разговор отряда (у того, кто прочитал)
        if (id == LoreBook.Letter && storyOn && stage == StDay2 && !letterTalked) { letterTalked = true; Play("letter"); }
        if (id == LoreBook.ArcanaLog && storyOn && !cellTalked) { cellTalked = true; Play("cell"); }
    }
    bool letterTalked, cellTalked;

    // ================= Реплики и субтитры =================
    class Line { public string who, text; public bool near; public float until; public Volunteer v; }
    readonly Queue<Line> lineQueue = new Queue<Line>();
    Line currentLine;
    static string toastText;
    static float toastUntil;

    public void Say(string who, string text) => Say(who, text, false);

    // near — слышно только рядом (разговоры между собой)
    public void Say(string who, string text, bool near)
    {
        if (string.IsNullOrEmpty(text)) return;
        lineQueue.Enqueue(new Line { who = who, text = text, near = near });
    }

    public static void Toast(string text)
    {
        toastText = text;
        toastUntil = Time.unscaledTime + 3.5f;
    }

    void UpdateSubtitles()
    {
        if (currentLine != null && Time.time >= currentLine.until) currentLine = null;
        if (currentLine != null || lineQueue.Count == 0) return;

        Line l = lineQueue.Dequeue();
        l.v = Volunteer.FindByName(l.who);
        if (l.v != null && l.v.IsDead) { UpdateSubtitles(); return; }
        Transform at = l.v != null && !l.v.IsHidden ? l.v.transform : null;
        float d = Voice.Speak(l.who, l.text, at);
        float read = Mathf.Clamp(1.4f + l.text.Length * 0.06f, 2.5f, 8f);
        float dur = d > 0f ? d + 0.35f : read;
        l.until = Time.time + dur;
        currentLine = l;
        if (l.v != null && Net.IsHost)
        {
            // смотрит на того, кто ответит; если отвечать некому — на игрока
            Transform listener = null;
            if (lineQueue.Count > 0)
            {
                Volunteer nv = Volunteer.FindByName(lineQueue.Peek().who);
                if (nv != null && nv != l.v) listener = nv.transform;
            }
            if (listener == null && PlayerHealth.Local != null && !l.near) listener = PlayerHealth.Local.transform;
            if (listener == null && lastSpeaker != null && lastSpeaker != l.v) listener = lastSpeaker.transform;
            l.v.SpeakFor(dur, listener);
        }
        lastSpeaker = l.v;
    }
    Volunteer lastSpeaker;

    bool LineVisible(Line l)
    {
        if (l == null) return false;
        if (!l.near || l.v == null || PlayerHealth.Local == null) return true;
        return Vector3.Distance(PlayerHealth.Local.transform.position, l.v.transform.position) < 26f;
    }

    // ================= Сценки камерой: плавный пролёт по точкам =================
    class CamKey { public float t; public System.Func<Vector3> pos, look; }
    class Cue { public float t; public System.Action act; public bool must; public bool done; }
    class Cine
    {
        public readonly List<CamKey> keys = new List<CamKey>();
        public readonly List<Cue> cues = new List<Cue>();
        public float length;
        public System.Action done;
        public float start;
        public bool fadeIn, fadeOut;             // затемнение (только в самом начале и в самом конце главы)
        public bool blendIn = true, blendOut = true;   // камера плавно уезжает от героя и возвращается к нему
        public bool waitTalk;                    // ждать, пока договорят
        public Vector3 fromPos; public Quaternion fromRot; public float fromFov = 60f;
        public CamKey K(float t, System.Func<Vector3> pos, System.Func<Vector3> look) { var k = new CamKey { t = t, pos = pos, look = look }; keys.Add(k); return k; }
        public void C(float t, System.Action act, bool must = false) { cues.Add(new Cue { t = t, act = act, must = must }); }
    }
    Cine cine;
    Camera cineCam;
    bool cinePanel;
    PlayerMovement frozen;
    Quaternion cineRot;
    float cineFade, cineBar = 1f;

    const float Blend = 1.6f;

    void PlayCinematic(Cine c)
    {
        if (cine != null) EndCinematic(true);
        if (cineCam == null)
        {
            GameObject go = new GameObject("CinematicCamera");
            cineCam = go.AddComponent<Camera>();
            cineCam.nearClipPlane = 0.2f;
            cineCam.farClipPlane = 3000f;
            cineCam.fieldOfView = 46f;
        }
        Camera main = Camera.main;
        if (main != null) { c.fromPos = main.transform.position; c.fromRot = main.transform.rotation; c.fromFov = main.fieldOfView; }
        else c.blendIn = false;
        cineCam.depth = (main != null ? main.depth : 0f) + 10f;
        cineCam.enabled = true;
        cine = c;
        c.start = Time.time;
        cinePanel = Panels.Open("cinematic");
        frozen = PlayerHealth.Local != null ? PlayerHealth.Local.GetComponent<PlayerMovement>() : null;
        if (frozen != null) frozen.enabled = false;
        if (c.fadeIn) { lineQueue.Clear(); currentLine = null; }
        Vector3 p = c.keys[0].pos(), l = c.keys[0].look();
        cineRot = c.blendIn ? c.fromRot : Quaternion.LookRotation((l - p).sqrMagnitude > 0.01f ? l - p : Vector3.forward);
        ApplyCine(0f, true);
    }

    void UpdateCinematic()
    {
        if (cine == null) return;
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) { EndCinematic(true); return; }
        float t = Time.time - cine.start;
        foreach (Cue q in cine.cues)
            if (!q.done && t >= q.t) { q.done = true; q.act(); }
        // кадры кончились, но реплика ещё звучит — ждём её (не дольше 10 секунд)
        bool talking = cine.waitTalk && (currentLine != null || lineQueue.Count > 0);
        if (t >= cine.length && (!talking || t >= cine.length + 10f)) { EndCinematic(false); return; }
        ApplyCine(Mathf.Min(t, cine.length), false);
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        float u2 = u * u, u3 = u2 * u;
        return 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
    }

    void ApplyCine(float t, bool snap)
    {
        List<CamKey> ks = cine.keys;
        int i = 0;
        while (i < ks.Count - 2 && t >= ks[i + 1].t) i++;
        CamKey k0 = ks[Mathf.Max(0, i - 1)], k1 = ks[i], k2 = ks[Mathf.Min(ks.Count - 1, i + 1)], k3 = ks[Mathf.Min(ks.Count - 1, i + 2)];
        float span = Mathf.Max(0.01f, k2.t - k1.t);
        float u = Mathf.Clamp01((t - k1.t) / span);
        Vector3 p = CatmullRom(k0.pos(), k1.pos(), k2.pos(), k3.pos(), u);
        Vector3 l = CatmullRom(k0.look(), k1.look(), k2.look(), k3.look(), u);
        Quaternion want = Quaternion.LookRotation((l - p).sqrMagnitude > 0.01f ? l - p : cineCam.transform.forward);
        cineRot = snap ? want : Quaternion.Slerp(cineRot, want, 1f - Mathf.Exp(-5f * Time.deltaTime));
        Quaternion rot = cineRot;
        float fov = 46f;
        float len = cine.length;
        // плавно от камеры героя в сценку...
        if (cine.blendIn && t < Blend)
        {
            float b = Mathf.SmoothStep(0f, 1f, t / Blend);
            p = Vector3.Lerp(cine.fromPos, p, b);
            rot = Quaternion.Slerp(cine.fromRot, rot, b);
            fov = Mathf.Lerp(cine.fromFov, fov, b);
        }
        // ...и из сценки обратно в глаза герою: игра продолжается без склейки
        Camera main = PlayerCamMain();
        if (cine.blendOut && main != null && t > len - Blend)
        {
            float b = Mathf.SmoothStep(0f, 1f, (t - (len - Blend)) / Blend);
            p = Vector3.Lerp(p, main.transform.position, b);
            rot = Quaternion.Slerp(rot, main.transform.rotation, b);
            fov = Mathf.Lerp(fov, main.fieldOfView, b);
        }
        cineBar = Mathf.Min(cine.blendIn ? Mathf.Clamp01(t / Blend) : 1f, cine.blendOut ? Mathf.Clamp01((len - t) / Blend) : 1f);
        cineCam.transform.SetPositionAndRotation(p, rot);
        cineCam.fieldOfView = fov;
        cineFade = Mathf.Max(cine.fadeIn ? Mathf.Clamp01(1f - t / 1.2f) : 0f, cine.fadeOut ? Mathf.Clamp01((t - (len - 1.2f)) / 1.2f) : 0f);
    }

    // Камера героя (не наша сценическая)
    Camera PlayerCamMain()
    {
        Camera m = Camera.main;
        return m != null && m != cineCam ? m : null;
    }

    void EndCinematic(bool skipped)
    {
        Cine c = cine;
        cine = null;
        if (cineCam != null) cineCam.enabled = false;
        if (cinePanel) Panels.Close("cinematic", true);
        cinePanel = false;
        if (frozen != null) frozen.enabled = true;
        frozen = null;
        if (c == null) return;
        if (skipped)
        {
            lineQueue.Clear(); currentLine = null;
            Voice.StopFlat();
            foreach (Cue q in c.cues) if (!q.done && q.must) { q.done = true; q.act(); }
        }
        c.done?.Invoke();
    }

    void PlayIntro()
    {
        introPlayed = true;
        if (airship != null) airship.Arrive(26f);
        Airship ship = airship;
        System.Func<Vector3> sp = () => ship != null ? ship.Position + Vector3.up * 4f : new Vector3(0f, 20f, -100f);
        Vector3 rift = new Vector3(0f, 0f, 160f);
        var c = new Cine { length = 34f, fadeIn = true, blendIn = false, blendOut = true };
        c.K(0f, () => new Vector3(-80f, 80f, -200f), () => rift);
        c.K(7f, () => new Vector3(-50f, 62f, -170f), () => rift + Vector3.up * 10f);
        c.K(13f, () => new Vector3(-20f, 48f, -140f), () => new Vector3(0f, 8f, 0f));
        c.K(19f, () => sp() + new Vector3(-34f, 2f, -18f), sp);
        c.K(25f, () => sp() + new Vector3(-16f, -2f, 18f), sp);
        c.K(30f, () => new Vector3(30f, 4f, -96f), sp);
        c.K(34f, () => new Vector3(38f, 4f, -86f), () => padPoint + Vector3.up * 1.5f);
        string[] s = Script["intro"];
        c.C(0.8f, () => Say(s[0], s[1]));
        c.C(6.5f, () => Say(s[2], s[3]));
        c.C(13f, () => Say(s[4], s[5]));
        c.C(21f, () => Say(s[6], s[7]));
        c.C(27f, () => Say(s[8], s[9]));
        // высадка прямо во время пролёта: камера опускается к герою, и игра уже идёт
        c.C(30.5f, () =>
        {
            if (airship != null) airship.Dock();
            TeleportLocal(padPoint);
            if (Net.IsHost && stage == StIntro) EnterStage(StLanding);
        }, true);
        PlayCinematic(c);
    }

    // Средняя точка живых тварей (куда смотреть камере)
    Vector3 EnemyCenter(bool dragon)
    {
        Vector3 sum = Vector3.zero;
        int n = 0;
        foreach (Enemy e in Enemy.All)
        {
            if (e == null || e.Health <= 0f || (e.kind == EnemyKind.Dragon) != dragon) continue;
            sum += e.transform.position; n++;
        }
        if (n > 0) return sum / n + Vector3.up * 1.2f;
        return EnemyManager.Instance != null ? EnemyManager.Instance.spawnCenter + Vector3.up * 8f : new Vector3(0f, 0f, 180f);
    }

    // Пришли в форт: камера поднимается над развалинами и смотрит на Раскол, разговор продолжается уже в игре
    void PlayFortArrival()
    {
        Vector3 c0 = courtyard;
        var c = new Cine { length = 13f };
        c.K(0f, () => c0 + new Vector3(10f, 3f, -16f), () => c0 + new Vector3(0f, 2f, 0f));
        c.K(4f, () => c0 + new Vector3(16f, 9f, -4f), () => c0 + new Vector3(-6f, 1f, 14f));
        c.K(8.5f, () => c0 + new Vector3(4f, 16f, 30f), () => new Vector3(0f, -5f, 180f));
        c.K(13f, () => c0 + new Vector3(-6f, 8f, 6f), () => c0);
        c.C(0.3f, () => Play("prep"));
        PlayCinematic(c);
    }

    // Наступила ночь: твари вылезают из Раскола и бегут к форту
    void PlayNightfall(string key)
    {
        var c = new Cine { length = 12f };
        Vector3 wall = northGate + new Vector3(0f, 7f, 6f);
        c.K(0f, () => wall + new Vector3(6f, 2f, -10f), () => wall + new Vector3(0f, -2f, 40f));
        c.K(4f, () => new Vector3(-24f, 16f, 140f), () => EnemyCenter(false));
        c.K(8f, () => EnemyCenter(false) + new Vector3(14f, 5f, -18f), () => EnemyCenter(false));
        c.K(12f, () => wall + new Vector3(-4f, 1f, -14f), () => EnemyCenter(false));
        c.C(2f, () => Play(key));
        PlayCinematic(c);
    }

    // Прилетел дракон: камера летит за ним
    void PlayDragon(Enemy d)
    {
        var c = new Cine { length = 9f };
        System.Func<Vector3> dp = () => d != null ? d.transform.position + Vector3.up * 2f : EnemyCenter(true);
        c.K(0f, () => northGate + new Vector3(0f, 9f, -8f), dp);
        c.K(4f, () => dp() + new Vector3(-16f, 6f, -16f), dp);
        c.K(9f, () => dp() + new Vector3(10f, 3f, -20f), dp);
        c.C(0.5f, () => Play("dragon"));
        PlayCinematic(c);
    }

    Vector3 ProtosCenter()
    {
        Vector3 sum = Vector3.zero;
        int n = 0;
        foreach (Volunteer v in Volunteer.Roster)
            if (v != null && v.role == VolunteerRole.Protos && v.chapter == 1 && !v.IsHidden) { sum += v.transform.position; n++; }
        return n > 0 ? sum / n + Vector3.up * 1.2f : courtyard + Vector3.up * 1.5f;
    }

    void PlayEnding()
    {
        endingShown = true;
        Airship ship = protosShip;
        if (ship != null) ship.Arrive(9f);
        System.Func<Vector3> sp = () => ship != null ? ship.Position : courtyard + Vector3.up * 18f;
        Vector3 c0 = courtyard;
        var c = new Cine { length = EndingLength, blendIn = true, blendOut = false, fadeOut = true, waitTalk = true };
        c.K(0f, () => c0 + new Vector3(-42f, 18f, -40f), sp);
        c.K(6f, () => c0 + new Vector3(-24f, 11f, -26f), sp);
        c.K(11f, () => c0 + new Vector3(-12f, 5f, -14f), () => Vector3.Lerp(sp(), ProtosCenter(), 0.6f));
        c.K(17f, () => c0 + new Vector3(11f, 2.5f, -10f), ProtosCenter);
        c.K(23f, () => c0 + new Vector3(13f, 4f, 9f), ProtosCenter);
        c.K(29f, () => c0 + new Vector3(-6f, 3f, 12f), ProtosCenter);
        c.K(33f, () => c0 + new Vector3(-4f, 9f, 16f), () => sp());
        c.K(38f, () => c0 + new Vector3(6f, 3.5f, -9f), () => c0 + Vector3.up * 1.6f);
        c.K(48f, () => c0 + new Vector3(-6f, 2.8f, -7f), () => c0 + Vector3.up * 1.6f);
        c.K(57f, () => c0 + new Vector3(0f, 8f, -16f), () => c0 + Vector3.up);
        c.K(64f, () => c0 + new Vector3(0f, 26f, -46f), () => new Vector3(0f, 10f, 160f));
        c.K(EndingLength, () => c0 + new Vector3(0f, 34f, -60f), () => new Vector3(0f, 14f, 170f));
        c.C(0.5f, () => Play("ending"));
        c.C(32f, () => TeleportLocal(courtyard + new Vector3(0f, 0.3f, -1f)), true);
        c.C(36f, () => Play("ending2"));
        c.C(60f, () => Play("ending3"));
        c.done = () =>
        {
            if (Panels.Open("chapter") || Panels.Is("chapter")) chapterOpen = true;
        };
        PlayCinematic(c);
    }

    void TeleportLocal(Vector3 p)
    {
        PlayerHealth me = PlayerHealth.Local;
        if (me == null) return;
        CharacterController cc = me.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        me.transform.position = p + new Vector3((Net.LocalId % 4) * 1.5f, 0f, 0f);
        if (cc != null) cc.enabled = true;
    }

    // ================= Экран =================
    GUIStyle sub, subWho, body, cardTitle, hint, bubble;
    Vector2 noteScroll;
    int readIndex = -1;
    int noteOpen = -1, noteFrame;
    bool journalOpen, chapterOpen;

    void Styles()
    {
        if (sub != null) return;
        sub = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true, alignment = TextAnchor.UpperCenter, normal = { textColor = Color.white } };
        subWho = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, normal = { textColor = new Color(1f, 0.8f, 0.42f) } };
        body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, normal = { textColor = new Color(0.95f, 0.92f, 0.85f) } };
        cardTitle = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = Color.white } };
        hint = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, normal = { textColor = new Color(0.8f, 0.78f, 0.72f) } };
        bubble = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
    }

    void OnGUI()
    {
        if (!GameRunning || stage < 0) return;
        if (GameDirector.Instance != null && GameDirector.Instance.IsOver) return;
        GUI.depth = -100;
        Styles();
        if (stage >= C2Wake) DrawC2Overlay();

        if (CinematicOn) { DrawCinematic(); return; }
        if (chapterOpen) { DrawChapter(); return; }

        if (noteOpen >= 0) DrawNote();
        else if (journalOpen) DrawJournal();
        else
        {
            if (StoryActive) DrawObjectives();
            else GUI.Label(new Rect(14, 150, 400, 20), "J — дневник (записки: " + LoreBook.Found.Count + " из " + LoreBook.Entries.Length + ")", Hud.Tiny);
            if (focus != null && !Panels.Any)
                GUI.Label(new Rect(0, Screen.height / 2f + 60, Screen.width, 26), focus.Prompt, Hud.Center);
            DrawBark();
        }
        DrawSubtitles();
        if (Time.unscaledTime < toastUntil)
        {
            float a = Mathf.Clamp01((toastUntil - Time.unscaledTime) / 0.5f);
            Rect r = new Rect(Screen.width / 2f - 300, 70, 600, 32);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            Hud.Fill(r, new Color(0f, 0f, 0f, 0.5f), 8);
            GUI.Label(r, toastText, Hud.Center);
            GUI.color = old;
        }
        if (!string.IsNullOrEmpty(Voice.Status))
            GUI.Label(new Rect(Screen.width - 330, Screen.height - 24, 320, 20), Voice.Status, new GUIStyle(Hud.Tiny) { alignment = TextAnchor.LowerRight });
    }

    // Субтитры: имя сверху, текст крупно, без лишних рамок
    void DrawSubtitles()
    {
        if (!LineVisible(currentLine)) return;
        float W = Mathf.Min(900f, Screen.width - 60f);
        bool narrator = currentLine.who == Narr;
        float h = sub.CalcHeight(new GUIContent(currentLine.text), W - 40f);
        float y = CinematicOn ? Screen.height - Screen.height * 0.12f + 10f : Screen.height - 150f - h;
        Rect r = new Rect((Screen.width - W) / 2f, y - 26f, W, h + 34f);
        if (!CinematicOn) Hud.Fill(new Rect(r.x + W * 0.1f, r.y, W * 0.8f, r.height), new Color(0f, 0f, 0f, 0.4f), 12);
        if (!narrator) GUI.Label(new Rect(r.x, r.y + 4, W, 22), currentLine.who.ToUpper(), subWho);
        FontStyle fs = sub.fontStyle;
        sub.fontStyle = narrator ? FontStyle.Italic : FontStyle.Normal;
        GUI.Label(new Rect(r.x + 20, r.y + 26, W - 40, h + 4), currentLine.text, sub);
        sub.fontStyle = fs;
    }

    // Выкрик в бою — коротко над головой
    void DrawBark()
    {
        if (barkWho == null || Time.time > barkUntil || barkWho.IsDead) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 top = barkWho.transform.position + Vector3.up * 2.5f;
        if (Vector3.Distance(cam.transform.position, top) > 30f) return;
        Vector3 sp = cam.WorldToScreenPoint(top);
        if (sp.z <= 0f) return;
        Vector2 size = bubble.CalcSize(new GUIContent(barkText));
        Rect r = new Rect(sp.x - size.x / 2f - 10f, Screen.height - sp.y - 30f, size.x + 20f, 26f);
        Hud.Fill(r, new Color(0f, 0f, 0f, 0.55f), 8);
        GUI.Label(r, barkText, bubble);
    }

    void DrawCinematic()
    {
        float bar = Screen.height * 0.12f * cineBar;
        Hud.Fill(new Rect(0, 0, Screen.width, bar), Color.black);
        Hud.Fill(new Rect(0, Screen.height - bar, Screen.width, bar), Color.black);
        if (cineFade > 0.001f) Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, cineFade));
        GUI.Label(new Rect(0, 12, Screen.width - 20, 20), "Пробел — пропустить   ", new GUIStyle(Hud.Tiny) { alignment = TextAnchor.UpperRight });
        DrawSubtitles();
    }

    struct Goal { public string text, hint; public bool done; public bool hasTarget; public Vector3 target; }

    List<Goal> Goals()
    {
        var g = new List<Goal>();
        Volunteer leader = Leader();
        Vector3 gp = leader != null ? leader.transform.position + Vector3.up * 2f : courtyard;
        string ready = leader == null ? "Дождись ночи"
                     : "Скажи " + (leader.role == VolunteerRole.Veteran ? "Гедрику" : leader.displayName) + ", что готов";
        string readyHint = "подойди и нажми E. Ночь начнётся сразу";
        int en = EnemyManager.Instance != null ? EnemyManager.Instance.AliveCount : 0;
        PlayerHotbar hb = LocalHotbar;
        switch (stage)
        {
            case StLanding:
            {
                Volunteer h = FindRole(VolunteerRole.Herald);
                g.Add(new Goal { text = "Поговори с глашатаем", hint = "он стоит у дирижабля. Подойди и нажми E", hasTarget = h != null, target = h != null ? h.transform.position + Vector3.up * 2f : padPoint });
                break;
            }
            case StToFort:
                g.Add(new Goal { text = "Иди в форт", hint = "по дороге к южным воротам", hasTarget = true, target = courtyard });
                break;
            case StPrep:
            {
                int next = -1;
                for (int i = 0; i < FortSpots.Length; i++) if ((built & (1 << i)) == 0) { next = i; break; }
                g.Add(new Goal { text = "Осмотри форт  " + Visited + " / " + FortSpots.Length, hint = next >= 0 ? "дальше: " + FortSpotNames[next] : "",
                                 done = next < 0, hasTarget = next >= 0, target = next >= 0 ? FortSpots[next] + Vector3.up * 1.5f : courtyard });
                g.Add(new Goal { text = "Познакомься с отрядом  " + Mathf.Min(MetCount, meetGoal) + " / " + meetGoal, hint = "подойди к любому и нажми E", done = MetCount >= meetGoal });
                if (PrepDone) g.Add(new Goal { text = ready, hint = readyHint, hasTarget = leader != null, target = gp });
                break;
            }
            case StDay2:
                g.Add(new Goal { text = "Подбери свёрток глашатая", hint = "у площадки дирижабля, к югу от форта", done = letter, hasTarget = !letter, target = letterPos + Vector3.up });
                if (Day2Done) g.Add(new Goal { text = ready, hint = readyHint, hasTarget = leader != null, target = gp });
                break;
            case StDay3:
                g.Add(new Goal { text = "Заколоти северные ворота", hint = "подойди к воротам и нажми E", done = Day3Done, hasTarget = !Day3Done, target = northGate + Vector3.up });
                if (Day3Done) g.Add(new Goal { text = ready, hint = readyHint, hasTarget = leader != null, target = gp });
                break;
            case StNight1:
            case StNight2:
                g.Add(new Goal { text = en > 0 ? "Отбей набег" : "Держись до рассвета", hint = en > 0 ? "тварей осталось: " + en : "" });
                g.Add(new Goal { text = "Береги отряд  " + SquadAlive + " / " + SquadTotal, hint = "погибшие не вернутся" });
                break;
            case StFinal:
                g.Add(new Goal { text = "Продержись  " + Mathf.FloorToInt(finalLeft / 60f) + ":" + Mathf.FloorToInt(finalLeft % 60f).ToString("00"), hint = "тварей: " + en });
                g.Add(new Goal { text = "Береги отряд  " + SquadAlive + " / " + SquadTotal, hint = "" });
                break;
            default:
                if (stage >= C2Wake) GoalsC2(g);
                break;
        }
        return g;
    }

    string StageTitle() => stage >= C2Wake ? C2StageName() : stage >= 0 && stage < StageNames.Length ? StageNames[stage] : "";

    static readonly string[] StageNames =
    {
        "Прибытие", "Высадка", "Дорога в форт", "До заката", "Первая ночь", "День второй", "Вторая ночь", "Последний день", "Последняя ночь", "Финал",
    };

    // Карточка задания: этап, задачи с галочками; подсказка — только у текущей задачи
    void DrawObjectives()
    {
        List<Goal> goals = Goals();
        int current = -1;
        for (int i = 0; i < goals.Count; i++) if (!goals[i].done) { current = i; break; }
        float W = 330f, x = 14f, y = 150f;
        float H = 44f + goals.Count * 25f + (current >= 0 && !string.IsNullOrEmpty(goals[current].hint) ? 20f : 0f) + 26f;
        Hud.Fill(new Rect(x, y, W, H), new Color(0f, 0f, 0f, 0.42f), 10);
        Hud.Fill(new Rect(x, y, 4, H), new Color(0.95f, 0.72f, 0.3f, 0.9f), 2);
        GUI.Label(new Rect(x + 14, y + 8, W - 24, 24), StageTitle(), cardTitle);
        float yy = y + 38f;
        for (int i = 0; i < goals.Count; i++)
        {
            Goal g = goals[i];
            Hud.Fill(new Rect(x + 16, yy + 6, 11, 11), g.done ? new Color(0.45f, 0.85f, 0.45f) : i == current ? new Color(1f, 0.8f, 0.4f) : new Color(1f, 1f, 1f, 0.25f), 3);
            Color old = GUI.color;
            GUI.color = g.done ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
            GUI.Label(new Rect(x + 34, yy, W - 44, 24), g.text, Hud.Small);
            GUI.color = old;
            yy += 25f;
            if (i == current && !string.IsNullOrEmpty(g.hint))
            {
                GUI.Label(new Rect(x + 34, yy - 4, W - 44, 20), g.hint, hint);
                yy += 20f;
            }
        }
        GUI.Label(new Rect(x + 16, yy + 2, W - 24, 20), "J — дневник: " + LoreBook.Found.Count + " из " + LoreBook.Entries.Length + " записок", hint);

        if (current >= 0 && goals[current].hasTarget) DrawMarker(goals[current].target);
    }

    void DrawMarker(Vector3 target)
    {
        Camera cam = Camera.main;
        if (cam == null || PlayerHealth.Local == null) return;
        Vector3 sp = cam.WorldToScreenPoint(target);
        float dist = Vector3.Distance(PlayerHealth.Local.transform.position, target);
        if (dist < 5f) return;
        bool behind = sp.z < 0f;
        float x = sp.x, y = Screen.height - sp.y;
        if (behind) { x = Screen.width - x; y = Screen.height - 60f; }
        x = Mathf.Clamp(x, 40f, Screen.width - 40f);
        y = Mathf.Clamp(y, 60f, Screen.height - 120f);
        Color c = new Color(1f, 0.8f, 0.35f, 0.85f);
        Hud.Fill(new Rect(x - 5, y - 5, 10, 10), c, 5);
        GUI.Label(new Rect(x - 60, y + 6, 120, 20), Mathf.RoundToInt(dist) + " м", Hud.CenterTiny);
    }

    // ================= Ввод игрока: E, J, Esc =================

    void LocalInput()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (noteOpen >= 0)
        {
            if (!Panels.Is("note")) { noteOpen = -1; return; }
            if (Time.frameCount != noteFrame && (kb.eKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) CloseNote();
            return;
        }
        if (journalOpen)
        {
            if (!Panels.Is("journal")) { journalOpen = false; return; }
            if (kb.jKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame) { journalOpen = false; readIndex = -1; Panels.Close("journal", true); }
            return;
        }
        if (CinematicOn || chapterOpen) return;

        if (kb.jKey.wasPressedThisFrame && !Panels.Any && Panels.Open("journal")) { journalOpen = true; readIndex = -1; return; }

        focus = FindFocus();
        if (focus != null && kb.eKey.wasPressedThisFrame) focus.Interact();
    }

    Interactable FindFocus()
    {
        if (Panels.Any || PlayerCarry.Busy || Cursor.lockState != CursorLockMode.Locked) return null;
        PlayerHealth me = PlayerHealth.Local;
        Camera cam = Camera.main;
        if (me == null || me.IsDead || cam == null) return null;
        // смотрим на камень/бочку или станок — пусть E достаётся им
        if (AimHelper.Aim(cam, me.transform, 3.5f, out RaycastHit hit))
        {
            if (hit.collider.GetComponentInParent<Throwable>() != null) return null;
            BuildPiece bp = hit.collider.GetComponentInParent<BuildPiece>();
            if (bp != null && bp.station != StationType.None) return null;
        }
        Vector3 fwd = cam.transform.forward; fwd.y = 0f;
        Interactable best = null;
        float bestScore = float.MaxValue;
        foreach (Interactable it in Interactable.All)
        {
            if (it == null || !it.CanInteract) continue;
            Vector3 to = it.InteractPoint - me.transform.position;
            float dy = to.y; to.y = 0f;
            float d = to.magnitude;
            if (d > it.InteractRange || dy < -2.5f || dy > 3f) continue;
            float ang = d > 0.01f ? Vector3.Angle(fwd, to) : 0f;
            if (ang > 60f && d > 1.2f) continue;
            float score = d + ang * 0.03f;
            if (score < bestScore) { bestScore = score; best = it; }
        }
        return best;
    }


    static int CountPieces()
    {
        int n = 0;
        foreach (BuildPiece p in BuildPiece.All) if (p != null && !p.village) n++;
        return n;
    }

    static int CountNear(Vector3 c, float r)
    {
        int n = 0;
        foreach (BuildPiece p in BuildPiece.All)
            if (p != null && !p.village && (p.transform.position - c).sqrMagnitude < r * r) n++;
        return n;
    }

    static List<Transform> Players()
    {
        var list = new List<Transform>();
        if (Net.Online)
        {
            foreach (NetworkPlayer np in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
                if (np.IsSpawned) list.Add(np.transform);
        }
        else if (PlayerHealth.Local != null) list.Add(PlayerHealth.Local.transform);
        return list;
    }

    void DrawNote()
    {
        LoreBook.Entry e = LoreBook.Entries[noteOpen];
        float W = Mathf.Min(680f, Screen.width - 40f), H = Mathf.Min(520f, Screen.height - 60f);
        Rect panel = new Rect((Screen.width - W) / 2f, (Screen.height - H) / 2f, W, H);
        Hud.Fill(panel, new Color(0.16f, 0.12f, 0.08f, 0.97f), 14);
        Hud.Fill(new Rect(panel.x + 10, panel.y + 10, W - 20, H - 20), new Color(0.82f, 0.74f, 0.56f, 0.12f), 10);
        GUI.Label(new Rect(panel.x + 28, panel.y + 18, W - 56, 30), e.title, Hud.Big);
        GUI.Label(new Rect(panel.x + 28, panel.y + 50, W - 56, 20), e.where, Hud.Tiny);
        Rect view = new Rect(panel.x + 28, panel.y + 80, W - 56, H - 140);
        float th = body.CalcHeight(new GUIContent(e.text), view.width - 20f) + 10f;
        noteScroll = GUI.BeginScrollView(view, noteScroll, new Rect(0, 0, view.width - 20f, th));
        GUI.Label(new Rect(0, 0, view.width - 20f, th), e.text, body);
        GUI.EndScrollView();
        Rect b = new Rect(panel.x + W / 2f - 80, panel.yMax - 52, 160, 36);
        Hud.Fill(b, b.Contains(Event.current.mousePosition) ? new Color(0.95f, 0.75f, 0.3f) : new Color(0.75f, 0.55f, 0.2f), 8);
        GUI.Label(b, "Закрыть (E)", Hud.Center);
        if (GUI.Button(b, GUIContent.none, GUIStyle.none)) CloseNote();
    }

    void DrawJournal()
    {
        float W = Mathf.Min(760f, Screen.width - 40f), H = Mathf.Min(560f, Screen.height - 60f);
        Rect panel = new Rect((Screen.width - W) / 2f, (Screen.height - H) / 2f, W, H);
        Hud.Fill(panel, new Color(0.1f, 0.08f, 0.06f, 0.96f), 14);

        if (readIndex >= 0)
        {
            LoreBook.Entry e = LoreBook.Entries[readIndex];
            GUI.Label(new Rect(panel.x + 28, panel.y + 18, W - 56, 30), e.title, Hud.Big);
            GUI.Label(new Rect(panel.x + 28, panel.y + 50, W - 56, 20), e.where, Hud.Tiny);
            Rect view = new Rect(panel.x + 28, panel.y + 80, W - 56, H - 140);
            float th = body.CalcHeight(new GUIContent(e.text), view.width - 20f) + 10f;
            noteScroll = GUI.BeginScrollView(view, noteScroll, new Rect(0, 0, view.width - 20f, th));
            GUI.Label(new Rect(0, 0, view.width - 20f, th), e.text, body);
            GUI.EndScrollView();
            Rect back = new Rect(panel.x + W / 2f - 80, panel.yMax - 52, 160, 36);
            Hud.Fill(back, back.Contains(Event.current.mousePosition) ? new Color(0.95f, 0.75f, 0.3f) : new Color(0.75f, 0.55f, 0.2f), 8);
            GUI.Label(back, "← Назад", Hud.Center);
            if (GUI.Button(back, GUIContent.none, GUIStyle.none)) readIndex = -1;
            return;
        }

        GUI.Label(new Rect(panel.x + 24, panel.y + 16, W - 48, 30), "Дневник Тото", Hud.Big);
        GUI.Label(new Rect(panel.x + 24, panel.y + 46, W - 48, 20),
                  "Записки, найденные в форте и вокруг. Найдено " + LoreBook.Found.Count + " из " + LoreBook.Entries.Length + ". Нажми на карточку, чтобы прочитать.", Hud.Tiny);
        float cw = (W - 48 - 12) / 2f, ch = 66f;
        for (int i = 0; i < LoreBook.Entries.Length; i++)
        {
            Rect c = new Rect(panel.x + 24 + (i % 2) * (cw + 12), panel.y + 78 + (i / 2) * (ch + 10), cw, ch);
            bool got = LoreBook.Found.Contains(i);
            bool hover = got && c.Contains(Event.current.mousePosition);
            Hud.Fill(c, got ? (hover ? new Color(0.9f, 0.7f, 0.3f, 0.35f) : new Color(1f, 1f, 1f, 0.09f)) : new Color(1f, 1f, 1f, 0.03f), 10);
            GUI.Label(new Rect(c.x + 14, c.y + 8, cw - 28, 24), got ? LoreBook.Entries[i].title : "???", cardTitle);
            GUI.Label(new Rect(c.x + 14, c.y + 34, cw - 28, 24), got ? LoreBook.Entries[i].where : "ещё не найдено", Hud.Tiny);
            if (got && GUI.Button(c, GUIContent.none, GUIStyle.none)) { readIndex = i; noteScroll = Vector2.zero; }
        }
        GUI.Label(new Rect(panel.x, panel.yMax - 30, W, 22), "J / Esc — закрыть", Hud.CenterTiny);
    }

    void DrawChapter()
    {
        if (stage >= C2Wake) { DrawChapter2(); return; }
        Hud.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.03f, 0.92f));
        float W = Mathf.Min(720f, Screen.width - 40f), H = 430f;
        Rect p = new Rect((Screen.width - W) / 2f, (Screen.height - H) / 2f, W, H);
        Hud.Fill(p, new Color(0.12f, 0.09f, 0.07f, 0.98f), 14);
        GUI.Label(new Rect(p.x, p.y + 22, W, 30), "ГЛАВА 1 ОКОНЧЕНА", Hud.CenterBig);
        GUI.Label(new Rect(p.x, p.y + 56, W, 24), "Брошенные на границе", Hud.Center);
        GUI.Label(new Rect(p.x + 40, p.y + 96, W - 80, 120),
            "Тото Миссури выжил у Раскола. Король Вердан бросил отряд, а люди князя Протоса увозят выживших в плен.\n" +
            "В темнице он поклянётся: Вердан ответит за всех, кого бросил у разлома.\n\n" +
            "Дальше — Глава 2: побег с гоблином Шпаком и скала Офелия.", body);
        GUI.Label(new Rect(p.x, p.y + 236, W, 24),
            "Выжило добровольцев: " + SquadAlive + " из " + SquadTotal + "     Записок найдено: " + LoreBook.Found.Count + " из " + LoreBook.Entries.Length, Hud.Center);

        Rect b1 = new Rect(p.x + W / 2f - 345, p.yMax - 90, 220, 48);
        Rect b2 = new Rect(p.x + W / 2f + 125, p.yMax - 90, 220, 48);
        Rect b3 = new Rect(p.x + W / 2f - 110, p.yMax - 90, 220, 48);
        if (Net.IsHost)
        {
            Hud.Fill(b3, b3.Contains(Event.current.mousePosition) ? new Color(1f, 0.82f, 0.4f) : new Color(0.9f, 0.62f, 0.22f), 8);
            GUI.Label(b3, "Дальше: Глава 2 →", Hud.Center);
            if (GUI.Button(b3, GUIContent.none, GUIStyle.none))
            {
                chapterOpen = false;
                Panels.Close("chapter", true);
                SendEvent(EvChapter2, 0);
            }
        }
        bool host = Net.IsHost;
        Hud.Fill(b1, host ? (b1.Contains(Event.current.mousePosition) ? new Color(0.95f, 0.75f, 0.3f) : new Color(0.75f, 0.55f, 0.2f)) : new Color(1f, 1f, 1f, 0.08f), 8);
        GUI.Label(b1, host ? "Остаться: оборона без конца" : "Решает тот, кто создал мир", Hud.Center);
        if (host && GUI.Button(b1, GUIContent.none, GUIStyle.none))
        {
            chapterOpen = false;
            Panels.Close("chapter", true);
            SendEvent(EvContinue, 0);
        }
        Hud.Fill(b2, b2.Contains(Event.current.mousePosition) ? new Color(1f, 1f, 1f, 0.25f) : new Color(1f, 1f, 1f, 0.12f), 8);
        GUI.Label(b2, "В главное меню", Hud.Center);
        if (GUI.Button(b2, GUIContent.none, GUIStyle.none))
        {
            chapterOpen = false;
            Panels.Close("chapter", false);
            GameDirector.ReturnToMenu();
        }
        // у остальных игроков окно закроется само, когда хост выберет «остаться»
        if (!host && (stage == StFree || stage >= C2Wake)) { chapterOpen = false; Panels.Close("chapter", true); }
    }}
