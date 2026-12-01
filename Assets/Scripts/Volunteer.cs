using System.Collections.Generic;
using UnityEngine;

public enum VolunteerRole { Fighter, Archer, Veteran, Smith, Herald, Protos, Goblin, Elder, Prisoner }

// Живой человек в мире: доброволец отряда Тото, глашатай Вердана или солдат Протоса.
//   - днём ходит возле поста, работает, переговаривается с другими; подойди и нажми E — поговорит голосом;
//   - ночью дерётся по-настоящему: бойцы бегают за тварями, обходят их, отскакивают от удара;
//     лучники держат дистанцию и стреляют с упреждением;
//   - солдаты Протоса появляются в финале: спускаются с корабля по канатам и рубят всех подряд.
// Думает только хост. Остальным игрокам хост рассылает, где кто стоит и что делает (StoryDirector).
// Модель собирается из фигур прямо в игре; всё на слое 2 — меч, стрелы и прицел игрока сквозь них проходят.
public class Volunteer : Interactable
{
    public const ulong OwnerBase = 1000000UL;
    public static readonly List<Volunteer> Roster = new List<Volunteer>();
    public static event System.Action<Volunteer> Died;

    [Header("Кто это")]
    public int npcId;
    public string displayName = "Доброволец";
    public string title = "";
    public VolunteerRole role = VolunteerRole.Fighter;
    public Color shirtColor = new Color(0.35f, 0.3f, 0.22f);
    public Color capeColor = new Color(0.3f, 0.12f, 0.1f);
    public Color hairColor = new Color(0.2f, 0.13f, 0.08f);
    public Color skinColor = new Color(0.78f, 0.6f, 0.48f);
    public bool hood;
    public bool helmet;
    public bool startHidden;              // появляется только по сюжету (солдаты Протоса)
    public int chapter = 1;               // из какой главы персонаж
    public Vector3[] patrol;              // маршрут обхода (стража в Главе 2)
    [TextArea] public string[] lines;     // что рассказывает на E (по кругу)

    [Header("Бой")]
    public float maxHealth = 120f;
    public float damage = 16f;
    public Vector3 post;                  // пост в обороне форта
    public float postYaw;

    public ulong OwnerId => OwnerBase + (ulong)npcId;
    public float Health { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsHidden { get; private set; }
    public bool Fights => role != VolunteerRole.Herald && role != VolunteerRole.Elder && role != VolunteerRole.Prisoner && !IsDead && !IsHidden;
    public float HealthFraction => maxHealth > 0f ? Mathf.Clamp01(Health / maxHealth) : 0f;
    public int Anim { get; private set; }   // 0 — стоит/идёт, 1 — замах, 2 — целится, 3 — работает, 4 — говорит
    public bool Speaking => Time.time < speakUntil;
    public bool Peaceful;                   // не лезет в бой (во время кат-сцен и разговоров)
    public int TalkIndex;

    enum Mode { Idle, Route, Guard, Descend, Follow }
    Mode mode = Mode.Idle;
    readonly List<Vector3> route = new List<Vector3>();
    int routeIndex;
    bool guardAfterRoute;
    public bool loopRoute;                // ходит по кругу (стража в Главе 2)
    Transform followTarget;
    CharacterController cc;
    float vy;
    Enemy foe;
    float nextAttack, windUntil, lastHurt, hurtFlash, strikeAt = -10f, dodgeUntil;
    Vector3 dodgeDir;
    bool winding;
    Vector3 lastPos, lastAnimPos;
    float stuckTime, walkPhase, animSpeed, deathT, foeTimer;
    float strafeSign = 1f, strafeSwap;
    float panicUntil, panicReady;     // строители, не воины: раненый бросает всё и бежит
    // жизнь днём
    Vector3 wanderGoal;
    float wanderWait, workUntil;
    // разговор
    float speakUntil, lookUntil;
    Transform lookAt;
    // спуск с корабля
    Vector3 descFrom, descTo;
    float descT, descDur;
    LineRenderer rope;
    int lastAnim;

    // Модель
    Transform model, legL, legR, armL, armR, torso, head;
    Renderer[] renderers;

    // Сеть (у тех, кто не хост)
    Vector3 netPos;
    float netYaw;

    public static Volunteer Find(ulong ownerId)
    {
        foreach (Volunteer v in Roster) if (v != null && v.OwnerId == ownerId) return v;
        return null;
    }

    public static Volunteer FindById(int id)
    {
        foreach (Volunteer v in Roster) if (v != null && v.npcId == id) return v;
        return null;
    }

    public Vector3 Forward => transform.forward;

    // Идти следом за кем-то (Шпак за Тото)
    public void Follow(Transform t) { followTarget = t; mode = t != null ? Mode.Follow : Mode.Idle; }

    public static Volunteer FindByName(string name)
    {
        foreach (Volunteer v in Roster) if (v != null && v.displayName == name) return v;
        return null;
    }

    public static bool IsNpcOwner(ulong ownerId) => ownerId >= OwnerBase && ownerId < OwnerBase + 1000UL;

    protected override void OnEnable() { base.OnEnable(); if (!Roster.Contains(this)) Roster.Add(this); }
    protected override void OnDisable() { base.OnDisable(); Roster.Remove(this); }

    void Awake()
    {
        Health = maxHealth;
        cc = gameObject.AddComponent<CharacterController>();
        cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.45f; cc.slopeLimit = 50f;
        gameObject.layer = 2;
        BuildModel();
        lastPos = lastAnimPos = netPos = transform.position;
        netYaw = transform.eulerAngles.y;
        wanderGoal = transform.position;
        strafeSign = Random.value < 0.5f ? -1f : 1f;
    }

    void Start()
    {
        if (startHidden) SetHidden(true);
    }

    // ================= Модель =================
    void BuildModel()
    {
        model = Joint(transform, "Model", Vector3.zero);
        bool protos = role == VolunteerRole.Protos;
        bool herald = role == VolunteerRole.Herald;
        Material shirt = MakeMat(shirtColor), cape = MakeMat(capeColor), skin = MakeMat(skinColor), hair = MakeMat(hairColor);
        Material leather = MakeMat(new Color(0.22f, 0.15f, 0.09f)), iron = MakeMat(new Color(0.45f, 0.46f, 0.5f)), wood = MakeMat(new Color(0.36f, 0.25f, 0.14f));
        Material pants = MakeMat(shirtColor * 0.55f + new Color(0.05f, 0.05f, 0.05f));
        Material plate = MakeMat(new Color(0.86f, 0.88f, 0.9f)), glow = MakeMat(new Color(0.3f, 0.65f, 1f), 2.2f);
        if (protos) { shirt = MakeMat(new Color(0.18f, 0.24f, 0.36f)); pants = shirt; leather = MakeMat(new Color(0.12f, 0.14f, 0.2f)); }
        bool goblin = role == VolunteerRole.Goblin, elder = role == VolunteerRole.Elder;
        if (goblin) skin = MakeMat(new Color(0.36f, 0.55f, 0.25f));

        legL = Joint(model, "LegL", new Vector3(-0.12f, 0.95f, 0f));
        legR = Joint(model, "LegR", new Vector3(0.12f, 0.95f, 0f));
        foreach (Transform leg in new[] { legL, legR })
        {
            Piece(leg, PrimitiveType.Capsule, new Vector3(0f, -0.45f, 0f), new Vector3(0.17f, 0.46f, 0.18f), pants);
            Piece(leg, PrimitiveType.Capsule, new Vector3(0f, -0.87f, 0.05f), new Vector3(0.17f, 0.1f, 0.26f), leather, new Vector3(90f, 0f, 0f));
            if (protos) Piece(leg, PrimitiveType.Capsule, new Vector3(0f, -0.5f, 0.05f), new Vector3(0.19f, 0.26f, 0.14f), plate);
        }
        torso = Joint(model, "Torso", new Vector3(0f, 1.28f, 0f));
        Piece(torso, PrimitiveType.Capsule, new Vector3(0f, 0.02f, 0f), new Vector3(0.46f, 0.36f, 0.28f), shirt);
        Piece(torso, PrimitiveType.Cylinder, new Vector3(0f, -0.27f, 0f), new Vector3(0.44f, 0.04f, 0.3f), leather);
        if (role == VolunteerRole.Veteran || role == VolunteerRole.Smith)
            Piece(torso, PrimitiveType.Capsule, new Vector3(0f, 0.06f, 0.02f), new Vector3(0.5f, 0.24f, 0.31f), role == VolunteerRole.Smith ? leather : iron);
        if (protos)
        {
            Piece(torso, PrimitiveType.Capsule, new Vector3(0f, 0.08f, 0.02f), new Vector3(0.52f, 0.27f, 0.33f), plate);
            Piece(torso, PrimitiveType.Sphere, new Vector3(0f, 0.12f, 0.17f), new Vector3(0.09f, 0.09f, 0.03f), glow);          // знак Протоса
            Piece(torso, PrimitiveType.Sphere, new Vector3(-0.3f, 0.22f, 0f), new Vector3(0.24f, 0.16f, 0.26f), plate);        // наплечники
            Piece(torso, PrimitiveType.Sphere, new Vector3(0.3f, 0.22f, 0f), new Vector3(0.24f, 0.16f, 0.26f), plate);
            Piece(torso, PrimitiveType.Cube, new Vector3(0f, -0.15f, -0.17f), new Vector3(0.46f, 0.95f, 0.03f), MakeMat(new Color(0.9f, 0.92f, 0.95f)), new Vector3(-6f, 0f, 0f));
        }
        else if (herald)
        {
            Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 0.55f, 0f), new Vector3(0.56f, 0.5f, 0.46f), cape);   // мантия до пола
            Piece(torso, PrimitiveType.Cube, new Vector3(0f, -0.1f, 0.15f), new Vector3(0.24f, 0.8f, 0.02f), MakeMat(new Color(0.85f, 0.65f, 0.2f)));
        }
        else Piece(torso, PrimitiveType.Cube, new Vector3(0f, -0.14f, -0.17f), new Vector3(0.44f, 0.92f, 0.03f), cape, new Vector3(-5f, 0f, 0f));

        head = Joint(model, "Head", new Vector3(0f, 1.76f, 0f));
        Piece(head, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.24f, 0.28f, 0.25f), skin);
        Piece(head, PrimitiveType.Sphere, new Vector3(0f, -0.02f, 0.12f), new Vector3(0.05f, 0.07f, 0.05f), skin);             // нос
        Material eyeMat = MakeMat(new Color(0.08f, 0.07f, 0.06f));
        Piece(head, PrimitiveType.Sphere, new Vector3(-0.055f, 0.03f, 0.11f), Vector3.one * 0.035f, eyeMat);
        Piece(head, PrimitiveType.Sphere, new Vector3(0.055f, 0.03f, 0.11f), Vector3.one * 0.035f, eyeMat);
        Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(0.12f, 0.06f, 0.12f), skin);            // шея
        if (protos)
        {
            Piece(head, PrimitiveType.Sphere, new Vector3(0f, 0.04f, -0.01f), new Vector3(0.3f, 0.32f, 0.31f), plate);
            Piece(head, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0.14f), new Vector3(0.2f, 0.035f, 0.03f), glow);           // светящаяся прорезь
            Piece(head, PrimitiveType.Cube, new Vector3(0f, 0.2f, -0.02f), new Vector3(0.03f, 0.1f, 0.26f), MakeMat(new Color(0.25f, 0.5f, 0.9f)));
        }
        else if (helmet)
        {
            Piece(head, PrimitiveType.Sphere, new Vector3(0f, 0.06f, 0f), new Vector3(0.29f, 0.24f, 0.29f), iron);
            Piece(head, PrimitiveType.Cube, new Vector3(0f, -0.01f, 0.14f), new Vector3(0.03f, 0.14f, 0.03f), iron);
        }
        else if (hood) Piece(head, PrimitiveType.Sphere, new Vector3(0f, 0.04f, -0.03f), new Vector3(0.31f, 0.31f, 0.31f), cape);
        else Piece(head, PrimitiveType.Sphere, new Vector3(0f, 0.07f, -0.02f), new Vector3(0.27f, 0.17f, 0.27f), hair);
        if (herald) Piece(head, PrimitiveType.Cylinder, new Vector3(0f, 0.16f, 0f), new Vector3(0.3f, 0.06f, 0.3f), MakeMat(new Color(0.15f, 0.1f, 0.1f)));
        if (goblin)
        {
            Piece(head, PrimitiveType.Capsule, new Vector3(-0.2f, 0.05f, -0.02f), new Vector3(0.06f, 0.14f, 0.05f), skin, new Vector3(0f, 0f, 65f));   // уши
            Piece(head, PrimitiveType.Capsule, new Vector3(0.2f, 0.05f, -0.02f), new Vector3(0.06f, 0.14f, 0.05f), skin, new Vector3(0f, 0f, -65f));
            Piece(head, PrimitiveType.Sphere, new Vector3(0f, -0.03f, 0.13f), new Vector3(0.08f, 0.07f, 0.1f), skin);                             // нос крючком
            Piece(head, PrimitiveType.Sphere, new Vector3(-0.06f, 0.04f, 0.11f), Vector3.one * 0.05f, MakeMat(new Color(1f, 0.85f, 0.2f), 1.5f));
            Piece(head, PrimitiveType.Sphere, new Vector3(0.06f, 0.04f, 0.11f), Vector3.one * 0.05f, MakeMat(new Color(1f, 0.85f, 0.2f), 1.5f));
        }
        if (elder)
        {
            Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 0.55f, 0f), new Vector3(0.58f, 0.52f, 0.48f), cape);                              // балахон до пола
            Piece(head, PrimitiveType.Capsule, new Vector3(0f, -0.2f, 0.1f), new Vector3(0.18f, 0.22f, 0.1f), MakeMat(new Color(0.88f, 0.88f, 0.86f)));   // длинная белая борода
            Piece(head, PrimitiveType.Sphere, new Vector3(-0.055f, 0.03f, 0.115f), Vector3.one * 0.045f, MakeMat(new Color(0.4f, 0.8f, 1f), 3f));   // глаза светятся ядром
            Piece(head, PrimitiveType.Sphere, new Vector3(0.055f, 0.03f, 0.115f), Vector3.one * 0.045f, MakeMat(new Color(0.4f, 0.8f, 1f), 3f));
        }
        if (role == VolunteerRole.Veteran) Piece(head, PrimitiveType.Sphere, new Vector3(0f, -0.11f, 0.08f), new Vector3(0.18f, 0.14f, 0.1f), MakeMat(new Color(0.75f, 0.75f, 0.72f))); // седая борода

        armL = Joint(model, "ArmL", new Vector3(-0.31f, 1.5f, 0f));
        armR = Joint(model, "ArmR", new Vector3(0.31f, 1.5f, 0f));
        foreach (Transform arm in new[] { armL, armR })
        {
            Piece(arm, PrimitiveType.Capsule, new Vector3(0f, -0.3f, 0f), new Vector3(0.13f, 0.32f, 0.14f), shirt);
            Piece(arm, PrimitiveType.Sphere, new Vector3(0f, -0.63f, 0f), Vector3.one * 0.11f, protos ? plate : skin);
        }
        // в руках
        switch (role)
        {
            case VolunteerRole.Archer:
                Piece(armL, PrimitiveType.Capsule, new Vector3(0f, -0.64f, 0.06f), new Vector3(0.035f, 0.38f, 0.035f), wood);
                Piece(armL, PrimitiveType.Capsule, new Vector3(0f, -0.36f, 0.13f), new Vector3(0.03f, 0.18f, 0.03f), wood, new Vector3(-28f, 0f, 0f));
                Piece(armL, PrimitiveType.Capsule, new Vector3(0f, -0.92f, 0.13f), new Vector3(0.03f, 0.18f, 0.03f), wood, new Vector3(28f, 0f, 0f));
                Piece(torso, PrimitiveType.Cylinder, new Vector3(0.12f, 0.1f, -0.2f), new Vector3(0.12f, 0.28f, 0.12f), leather, new Vector3(20f, 0f, 0f)); // колчан
                break;
            case VolunteerRole.Smith:
                Piece(armR, PrimitiveType.Cylinder, new Vector3(0f, -0.66f, 0.3f), new Vector3(0.05f, 0.36f, 0.05f), wood, new Vector3(90f, 0f, 0f));
                Piece(armR, PrimitiveType.Cube, new Vector3(0f, -0.66f, 0.66f), new Vector3(0.17f, 0.17f, 0.26f), iron);
                break;
            case VolunteerRole.Elder:
                Piece(armR, PrimitiveType.Cylinder, new Vector3(0f, -0.66f, 0.05f), new Vector3(0.05f, 0.85f, 0.05f), wood);   // посох
                break;
            case VolunteerRole.Goblin:
                Piece(armR, PrimitiveType.Cube, new Vector3(0f, -0.66f, 0.25f), new Vector3(0.04f, 0.02f, 0.4f), iron);   // нож
                break;
            case VolunteerRole.Prisoner:
                break;
            case VolunteerRole.Herald:
                Piece(armR, PrimitiveType.Cylinder, new Vector3(0f, -0.66f, 0.08f), new Vector3(0.06f, 0.14f, 0.06f), MakeMat(new Color(0.86f, 0.8f, 0.64f)), new Vector3(0f, 0f, 90f));
                break;
            case VolunteerRole.Protos:
                Piece(armR, PrimitiveType.Cylinder, new Vector3(0f, -0.66f, 0.35f), new Vector3(0.045f, 1.0f, 0.045f), MakeMat(new Color(0.75f, 0.78f, 0.82f)), new Vector3(90f, 0f, 0f));   // копьё
                Piece(armR, PrimitiveType.Capsule, new Vector3(0f, -0.66f, 1.42f), new Vector3(0.08f, 0.2f, 0.03f), glow, new Vector3(90f, 0f, 0f));
                Piece(armL, PrimitiveType.Cube, new Vector3(-0.08f, -0.52f, 0.08f), new Vector3(0.06f, 0.85f, 0.5f), plate);                           // ростовой щит
                Piece(armL, PrimitiveType.Cube, new Vector3(-0.12f, -0.52f, 0.08f), new Vector3(0.02f, 0.5f, 0.06f), glow);
                break;
            default:
                Piece(armR, PrimitiveType.Cube, new Vector3(0f, -0.66f, 0.52f), new Vector3(0.05f, 0.02f, 0.85f), iron);
                Piece(armR, PrimitiveType.Cube, new Vector3(0f, -0.66f, 0.06f), new Vector3(0.22f, 0.03f, 0.04f), iron);
                if (role == VolunteerRole.Veteran)
                    Piece(armL, PrimitiveType.Cylinder, new Vector3(-0.08f, -0.5f, 0.05f), new Vector3(0.55f, 0.03f, 0.55f), MakeMat(new Color(0.35f, 0.12f, 0.1f)), new Vector3(0f, 0f, 90f)); // щит
                break;
        }
        if (goblin) model.localScale = Vector3.one * 0.72f;
        SetLayerRecursive(model.gameObject, 2);
        renderers = model.GetComponentsInChildren<Renderer>();
    }

    // ================= Команды от сюжета (только хост) =================
    public void SetRoute(Vector3[] points, bool thenGuard)
    {
        route.Clear();
        route.AddRange(points);
        routeIndex = 0;
        guardAfterRoute = thenGuard;
        mode = Mode.Route;
        stuckTime = 0f;
    }

    public void Guard() { mode = Mode.Guard; wanderGoal = post; }

    public void TeleportTo(Vector3 p, float yaw)
    {
        bool was = cc.enabled;
        cc.enabled = false;
        transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
        cc.enabled = was;
        lastPos = lastAnimPos = netPos = p;
        netYaw = yaw;
        wanderGoal = p;
    }

    public void TeleportToPost() { TeleportTo(post, postYaw); mode = Mode.Guard; }

    public void SetHidden(bool hidden)
    {
        IsHidden = hidden;
        if (model != null) model.gameObject.SetActive(!hidden);
        if (cc != null) cc.enabled = !hidden && Net.IsHost && mode != Mode.Descend;
        if (rope != null) rope.enabled = !hidden && mode == Mode.Descend;
    }

    // Спуск по канату с корабля (хост); потом — сразу в бой
    public void Descend(Vector3 from, Vector3 to, float seconds)
    {
        mode = Mode.Descend;
        descFrom = from; descTo = to; descT = 0f; descDur = Mathf.Max(0.5f, seconds);
        post = to;
        SetHidden(false);
        if (cc != null) cc.enabled = false;
        transform.position = from;
        EnsureRope();
        rope.enabled = true;
    }

    void EnsureRope()
    {
        if (rope != null) return;
        GameObject g = new GameObject("Rope");
        g.transform.SetParent(transform, false);
        rope = g.AddComponent<LineRenderer>();
        rope.positionCount = 2;
        rope.widthMultiplier = 0.05f;
        rope.material = MakeMat(new Color(0.55f, 0.45f, 0.3f));
        rope.enabled = false;
    }

    // Говорит: жестикулирует и смотрит на собеседника
    public void SpeakFor(float seconds, Transform listener)
    {
        speakUntil = Time.time + Mathf.Max(0.5f, seconds);
        if (listener != null) LookAt(listener, seconds + 0.6f);
    }

    public void LookAt(Transform t, float seconds)
    {
        lookAt = t;
        lookUntil = Time.time + seconds;
    }

    public void Revive()
    {
        if (!IsDead) { Health = maxHealth; return; }
        IsDead = false;
        Health = maxHealth * 0.6f;
        deathT = 0f;
        model.localRotation = Quaternion.identity;
        model.localPosition = Vector3.zero;
    }

    // Тварь ударила (вызывает хост)
    public void TakeHit(float dmg)
    {
        if (IsDead || IsHidden) return;
        float k = role == VolunteerRole.Veteran ? 0.75f : role == VolunteerRole.Protos ? 0.4f : role == VolunteerRole.Goblin ? 0.3f : 1f;
        Health -= dmg * k;
        lastHurt = Time.time;
        hurtFlash = 1f;
        CombatFx.Play(CombatFx.Snd.Hurt, transform.position + Vector3.up * 1.2f, 0.6f, 0.9f);
        if (Health <= 0f) Die();
    }

    void Die()
    {
        if (IsDead) return;
        IsDead = true;
        Health = 0f;
        winding = false;
        Anim = 0;
        CombatFx.Play(CombatFx.Snd.Fall, transform.position, 0.9f, 1f);
        Died?.Invoke(this);
    }

    // ================= Каждый кадр =================
    void Update()
    {
        if (StoryDirector.GameRunning && !IsHidden)
        {
            if (Net.IsHost) Think();
            else FollowNet();
        }
        if (Net.IsHost && Anim != lastAnim)
        {
            if (Anim == 1 && lastAnim != 1 && Random.value < 0.25f) StoryDirector.Bark(this);
            lastAnim = Anim;
        }
        Animate();
        if (rope != null && rope.enabled)
        {
            rope.SetPosition(0, new Vector3(transform.position.x, descFrom.y + 1.5f, transform.position.z));
            rope.SetPosition(1, transform.position + Vector3.up * 1.6f);
        }
    }

    void Think()
    {
        if (mode == Mode.Descend) { ThinkDescend(); return; }
        if (cc == null || !cc.enabled) return;
        Vector3 move = Vector3.zero;
        float spd = 0f;
        Vector3 face = Vector3.zero;

        if (IsDead) { Gravity(Vector3.zero, 0f); return; }

        // лечится, если давно не били
        if (Time.time - lastHurt > 10f && Health < maxHealth) Health = Mathf.Min(maxHealth, Health + 3f * Time.deltaTime);

        foeTimer -= Time.deltaTime;
        if (foeTimer <= 0f || (foe != null && foe.Health <= 0f)) { foeTimer = 0.25f; foe = Peaceful ? null : FindFoe(); }
        Anim = 0;
        // паника: сильно ранен и тварь рядом — бежит прочь, зовёт на помощь
        if (role != VolunteerRole.Protos && foe != null && HealthFraction < 0.35f && Time.time > panicReady
            && Vector3.Distance(foe.transform.position, transform.position) < 6f)
        {
            panicUntil = Time.time + Random.Range(2.5f, 4f);
            panicReady = panicUntil + Random.Range(6f, 10f);
            winding = false;
            StoryDirector.Bark(this, true);
        }
        if (Time.time < panicUntil && foe != null)
        {
            Vector3 away = transform.position - foe.transform.position; away.y = 0f;
            Vector3 home = post - transform.position; home.y = 0f;
            move = (away.normalized * 1.2f + home.normalized * 0.5f).normalized; spd = 5.6f;
            face = move;
        }
        else if (Time.time < dodgeUntil)
        {
            move = dodgeDir; spd = 6.5f;
            if (foe != null) { face = foe.transform.position - transform.position; face.y = 0f; }
        }
        else if (foe != null && role != VolunteerRole.Herald)
        {
            Vector3 to = foe.transform.position - transform.position; to.y = 0f;
            float d = to.magnitude;
            Vector3 dir = d > 0.01f ? to / d : transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dir) * strafeSign;
            face = to;
            strafeSwap -= Time.deltaTime;
            if (strafeSwap <= 0f) { strafeSwap = Random.Range(1.2f, 3f); strafeSign = -strafeSign; }

            if (role == VolunteerRole.Archer)
            {
                Anim = 2;
                if (d < 5f && !foe.DragonFlying) { move = (-dir + side * 0.6f).normalized; spd = 4.6f; }       // отходит
                else if (Time.time < nextAttack - 1.2f) { move = side; spd = 1.6f; }                          // переступает
                if (Time.time >= nextAttack && Vector3.Angle(transform.forward, to) < 25f) Shoot(foe);
            }
            else
            {
                float reach = 1.5f + 0.45f * foe.bodyScale + (role == VolunteerRole.Protos ? 0.8f : 0f);
                // тварь замахнулась на него — отскакивает
                if (!winding && d < reach + 1.5f && foe.CurrentState == Enemy.State.WindUp && Random.value < (role == VolunteerRole.Protos ? 0.02f : 0.06f))
                {
                    dodgeDir = (-dir + side).normalized;
                    dodgeUntil = Time.time + 0.35f;
                }
                if (winding)
                {
                    Anim = 1;
                    if (Time.time >= windUntil)
                    {
                        winding = false;
                        strikeAt = Time.time;
                        float cd = role == VolunteerRole.Smith ? 1.5f : role == VolunteerRole.Protos ? 0.7f : 1.05f;
                        nextAttack = Time.time + cd + Random.value * 0.3f;
                        if (d < reach + 0.8f && foe.Health > 0f) Strike(foe, dir);
                    }
                }
                else if (d > reach * 0.85f) { move = (dir + side * 0.15f).normalized; spd = role == VolunteerRole.Protos ? 6.2f : 5.4f; }
                else if (Time.time >= nextAttack) { winding = true; windUntil = Time.time + (role == VolunteerRole.Protos ? 0.3f : 0.45f); Anim = 1; }
                else { move = (side - dir * 0.3f).normalized; spd = 2.2f; }                                   // кружит, пока восстанавливается
            }
        }
        else
        {
            winding = false;
            if (mode == Mode.Route && routeIndex < route.Count)
            {
                Vector3 to = route[routeIndex] - transform.position; to.y = 0f;
                if (to.magnitude < 1.2f) { routeIndex++; stuckTime = 0f; }
                else { move = to.normalized; spd = 3.4f; face = to; }
                // застрял — через 5 секунд просто переносимся к следующей точке
                Vector3 moved = transform.position - lastPos; moved.y = 0f;
                stuckTime = moved.magnitude < spd * Time.deltaTime * 0.25f ? stuckTime + Time.deltaTime : 0f;
                if (stuckTime > 5f && routeIndex < route.Count) { TeleportTo(route[routeIndex], transform.eulerAngles.y); routeIndex++; stuckTime = 0f; }
                if (routeIndex >= route.Count) { if (loopRoute && route.Count > 1) routeIndex = 0; else mode = guardAfterRoute ? Mode.Guard : Mode.Idle; }
            }
            else if (mode == Mode.Follow && followTarget != null)
            {
                Vector3 to = followTarget.position - transform.position; to.y = 0f;
                float d = to.magnitude;
                if (d > 12f) TeleportTo(followTarget.position - followTarget.forward * 1.5f, followTarget.eulerAngles.y);
                else if (d > 2.4f) { move = to / d; spd = d > 5f ? 5.2f : 3.2f; face = to; }
                else face = to;
            }
            else if (mode == Mode.Guard)
            {
                bool night = GameDirector.Instance != null && GameDirector.Instance.IsNight;
                if (night || Speaking || StoryDirector.CinematicOn || role == VolunteerRole.Protos || role == VolunteerRole.Goblin || role == VolunteerRole.Elder || role == VolunteerRole.Prisoner)
                {
                    Vector3 to = post - transform.position; to.y = 0f;
                    if (to.magnitude > 0.7f && !Speaking) { move = to.normalized; spd = to.magnitude > 4f ? 4.5f : 2.2f; face = to; }
                    else face = Quaternion.Euler(0f, postYaw, 0f) * Vector3.forward;
                }
                else DayLife(ref move, ref spd, ref face);
            }
            // рядом игрок — поворачивается к нему
            Transform pl = PlayerHealth.Local != null ? PlayerHealth.Local.transform : null;
            if (spd == 0f && pl != null && (pl.position - transform.position).sqrMagnitude < 16f)
            {
                face = pl.position - transform.position; face.y = 0f;
                if (Anim == 3) Anim = 0;
            }
            if (Speaking) Anim = 4;
        }
        // смотрит на собеседника
        if (spd == 0f && lookAt != null && Time.time < lookUntil)
        {
            Vector3 f = lookAt.position - transform.position; f.y = 0f;
            if (f.sqrMagnitude > 0.01f) face = f;
        }
        lastPos = transform.position;
        Gravity(move, spd);
        if (face.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), 400f * Time.deltaTime);
    }

    // Днём: не стоит столбом — ходит по своему участку, иногда работает
    void DayLife(ref Vector3 move, ref float spd, ref Vector3 face)
    {
        if (Time.time < workUntil) { Anim = 3; face = Quaternion.Euler(0f, postYaw, 0f) * Vector3.forward; return; }
        Vector3 to = wanderGoal - transform.position; to.y = 0f;
        if (to.magnitude > 0.6f)
        {
            move = to.normalized; spd = 1.7f; face = to;
            Vector3 moved = transform.position - lastPos; moved.y = 0f;
            stuckTime = moved.magnitude < spd * Time.deltaTime * 0.25f ? stuckTime + Time.deltaTime : 0f;
            if (stuckTime > 2.5f) { wanderGoal = post; stuckTime = 0f; }
            return;
        }
        wanderWait -= Time.deltaTime;
        if (wanderWait > 0f) return;
        wanderWait = Random.Range(4f, 11f);
        float r = Random.value;
        if (r < 0.3f && (role == VolunteerRole.Smith || role == VolunteerRole.Fighter)) { workUntil = Time.time + Random.Range(4f, 8f); return; }
        if (r < 0.5f) { wanderGoal = post; return; }
        Vector2 c = Random.insideUnitCircle * 5f;
        Vector3 goal = post + new Vector3(c.x, 0f, c.y);
        // только туда, где есть пол и нет стены
        if (Physics.Raycast(goal + Vector3.up * 2.5f, Vector3.down, out RaycastHit h, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore)
            && Mathf.Abs(h.point.y - post.y) < 0.8f
            && !Physics.Linecast(transform.position + Vector3.up, h.point + Vector3.up, ~(1 << 2), QueryTriggerInteraction.Ignore))
            wanderGoal = h.point;
    }

    void ThinkDescend()
    {
        descT += Time.deltaTime / descDur;
        float t = Mathf.Clamp01(descT);
        Vector3 p = Vector3.Lerp(descFrom, descTo, t);
        p.y = Mathf.Lerp(descFrom.y, descTo.y, 1f - (1f - t) * (1f - t));
        transform.position = p;
        Anim = 0;
        if (t >= 1f)
        {
            if (rope != null) rope.enabled = false;
            cc.enabled = true;
            lastPos = lastAnimPos = transform.position;
            CombatFx.Play(CombatFx.Snd.Fall, transform.position, 0.5f, 1.2f);
            mode = Mode.Guard;
        }
    }

    void Gravity(Vector3 dir, float spd)
    {
        vy = cc.isGrounded ? -2f : vy - 20f * Time.deltaTime;
        cc.Move((dir * spd + Vector3.up * vy) * Time.deltaTime);
    }

    Enemy FindFoe()
    {
        bool archer = role == VolunteerRole.Archer;
        bool protos = role == VolunteerRole.Protos;
        float range = archer ? 40f : protos ? 45f : mode == Mode.Guard ? 30f : 12f;
        float leash = archer || protos ? 999f : mode == Mode.Guard ? 38f : 16f;
        Vector3 anchor = mode == Mode.Guard ? post : transform.position;
        Enemy best = null;
        float bestD = float.MaxValue;
        foreach (Enemy e in Enemy.All)
        {
            if (e == null || !e.enabled || !e.Simulated || e.Health <= 0f || e.Climbing) continue;
            if (!archer && e.DragonFlying) continue;   // летящего дракона мечом не достать
            Vector3 p = e.transform.position;
            float d = Vector3.Distance(p, transform.position);
            if (d > range || Vector3.Distance(p, anchor) > leash) continue;
            if (!archer && Mathf.Abs(p.y - transform.position.y) > 3f) continue;   // со стены вниз не прыгает
            if (archer && !ClearShot(e)) continue;   // лучник не стреляет сквозь стены
            if (e == foe) d -= 3f;   // держимся за свою цель
            if (d < bestD) { bestD = d; best = e; }
        }
        return best;
    }

    bool ClearShot(Enemy e)
    {
        Vector3 from = transform.position + Vector3.up * 1.6f;
        Vector3 to = e.transform.position + Vector3.up * e.bodyScale;
        if (Physics.Linecast(from, to, out RaycastHit h, ~(1 << 2), QueryTriggerInteraction.Ignore))
            return h.collider.GetComponentInParent<Enemy>() != null;
        return true;
    }

    void Strike(Enemy e, Vector3 dir)
    {
        bool heavy = role == VolunteerRole.Smith;
        bool protos = role == VolunteerRole.Protos;
        HitInfo h = new HitInfo
        {
            damage = damage * Random.Range(0.85f, 1.15f),
            dir = (dir + Vector3.down * (heavy ? 0.6f : 0.1f)).normalized,
            part = Random.value < 0.15f ? BodyPartType.Head : BodyPartType.Torso,
            type = heavy ? HitType.Chop : protos ? HitType.Thrust : HitType.Slash,
            heavy = heavy || protos,
            embed = false,
        };
        e.Flash();
        e.ApplyHit(h, OwnerId);
        Vector3 at = e.transform.position + Vector3.up * 1.1f * e.bodyScale;
        CombatFx.Ichor(at, -dir, 5);
        CombatFx.Play(heavy || protos ? CombatFx.Snd.FleshHeavy : CombatFx.Snd.Flesh, at, 0.7f, Random.Range(0.9f, 1.1f));
    }

    void Shoot(Enemy e)
    {
        nextAttack = Time.time + 2.0f + Random.value * 0.8f;
        strikeAt = Time.time;
        Vector3 origin = transform.position + Vector3.up * 1.5f + transform.forward * 0.6f;
        Vector3 target = e.transform.position + Vector3.up * (e.kind == EnemyKind.Dragon ? 2.2f : 1.0f * e.bodyScale);
        float dist = Vector3.Distance(origin, target);
        float lead = e.DragonFlying ? 1.2f : 0.7f;
        target += e.transform.forward * e.speed * (e.DragonFlying ? 3f : 1f) * (dist / 42f) * lead;   // упреждение
        target.y += dist * 0.02f;                                                                      // на сопротивление воздуха
        Vector3 v = Ballistic(origin, target, 42f) + Random.insideUnitSphere * 0.9f;
        EnemyManager.NpcArrow(origin, v, transform.root);
    }

    static Vector3 Ballistic(Vector3 from, Vector3 to, float speed)
    {
        Vector3 d = to - from;
        Vector3 flat = new Vector3(d.x, 0f, d.z);
        float x = flat.magnitude, y = d.y, g = 9.81f, v2 = speed * speed;
        float disc = v2 * v2 - g * (g * x * x + 2f * y * v2);
        if (disc < 0f || x < 0.1f) return d.normalized * speed;
        float ang = Mathf.Atan((v2 - Mathf.Sqrt(disc)) / (g * x));
        return flat.normalized * Mathf.Cos(ang) * speed + Vector3.up * Mathf.Sin(ang) * speed;
    }

    // ================= Сеть =================
    public void NetApply(Vector3 pos, float yaw, float hpFraction, bool dead, bool hidden, int anim)
    {
        if (Net.IsHost) return;
        if ((pos - transform.position).sqrMagnitude > 100f) { transform.position = pos; lastAnimPos = pos; }
        netPos = pos;
        netYaw = yaw;
        Health = hpFraction * maxHealth;
        if (anim == 1 && Anim != 1) winding = true;
        if (anim != 1 && Anim == 1) strikeAt = Time.time;
        if (anim == 2 && Anim == 2 && Random.value < 0.02f) strikeAt = Time.time;
        if (anim == 4 && !Speaking) speakUntil = Time.time + 0.5f;
        Anim = anim;
        if (hidden != IsHidden) SetHidden(hidden);
        if (dead && !IsDead) { IsDead = true; Died?.Invoke(this); }
        else if (!dead && IsDead) Revive();
    }

    void FollowNet()
    {
        transform.position = Vector3.Lerp(transform.position, netPos, 12f * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, netYaw, 0f), 12f * Time.deltaTime);
    }

    // ================= Анимация (у всех) =================
    void Animate()
    {
        if (model == null) return;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 delta = transform.position - lastAnimPos; delta.y = 0f;
        lastAnimPos = transform.position;
        animSpeed = Mathf.Lerp(animSpeed, Mathf.Min(delta.magnitude / dt, 7f), 10f * dt);

        if (IsDead)
        {
            deathT = Mathf.Min(1f, deathT + dt * 2.2f);
            model.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-88f, 0f, 0f), deathT * deathT);
            model.localPosition = new Vector3(0f, 0.12f * deathT, 0f);
            return;
        }

        float k = Mathf.Clamp01(animSpeed / 4f);
        float run = Mathf.Clamp01((animSpeed - 3.5f) / 2.5f);
        walkPhase += animSpeed * dt * (2.6f - run * 0.5f);
        float s = Mathf.Sin(walkPhase);
        float t = Time.time + npcId * 1.7f;
        legL.localRotation = Quaternion.Euler(s * (38f + run * 14f) * k, 0f, 0f);
        legR.localRotation = Quaternion.Euler(-s * (38f + run * 14f) * k, 0f, 0f);
        // дыхание и лёгкое покачивание, чтобы не стоял статуей
        float breath = Mathf.Sin(t * 1.6f) * 2f;
        Quaternion armLRot = Quaternion.Euler(-s * 30f * k + breath, 0f, -5f - breath * 0.5f);
        Quaternion armRRot = Quaternion.Euler(s * 30f * k + breath, 0f, 5f + breath * 0.5f);
        Quaternion headRot = Quaternion.Euler(Mathf.Sin(t * 0.7f) * 3f, Mathf.Sin(t * 0.37f) * 12f * (1f - k), 0f);

        float since = Time.time - strikeAt;
        if (role == VolunteerRole.Archer && Anim == 2)
        {
            armLRot = Quaternion.Euler(-88f, 0f, 0f);
            float pull = since < 0.15f ? 0f : Mathf.Clamp01((since - 0.15f) / 1.2f);
            armRRot = Quaternion.Euler(-88f + pull * 10f, 0f, 35f * pull);
        }
        else if (Anim == 1)
            armRRot = role == VolunteerRole.Protos ? Quaternion.Euler(-70f, 0f, 30f) : Quaternion.Euler(-160f, 0f, 20f);   // замах
        else if (since < 0.35f && role != VolunteerRole.Archer)
            armRRot = role == VolunteerRole.Protos
                ? Quaternion.Euler(-90f, 0f, Mathf.Lerp(30f, 0f, Mathf.Clamp01(since / 0.1f)))                              // выпад копьём
                : Quaternion.Euler(Mathf.Lerp(-160f, 30f, Mathf.Clamp01(since / 0.12f)), 0f, 10f);                         // удар
        else if (Anim == 3)
            armRRot = Quaternion.Euler(Mathf.Lerp(-120f, 10f, Mathf.Abs(Mathf.Sin(t * 3.2f))), 0f, 8f);                    // работает молотом/топором
        else if (Anim == 4)
        {
            armRRot = Quaternion.Euler(-35f + Mathf.Sin(t * 3.1f) * 18f, 0f, 14f + Mathf.Sin(t * 2.3f) * 10f);            // жестикулирует
            armLRot = Quaternion.Euler(-15f + Mathf.Sin(t * 2.6f + 1f) * 10f, 0f, -10f);
            headRot = Quaternion.Euler(Mathf.Sin(t * 4.1f) * 4f, Mathf.Sin(t * 1.3f) * 6f, 0f);
        }
        if (role == VolunteerRole.Protos && Anim != 4) armLRot = Quaternion.Euler(-40f, 20f, 0f);                         // щит перед собой
        armL.localRotation = Quaternion.Slerp(armL.localRotation, armLRot, 18f * dt);
        armR.localRotation = Quaternion.Slerp(armR.localRotation, armRRot, (Anim == 1 || since < 0.15f ? 30f : 14f) * dt);
        head.localRotation = Quaternion.Slerp(head.localRotation, headRot, 6f * dt);
        torso.localRotation = Quaternion.Euler(k * 4f + run * 8f + (Anim == 3 ? 12f : 0f), Anim == 1 ? -18f : 0f, 0f);
        model.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Cos(walkPhase)) * (0.05f + run * 0.05f) * k, 0f);

        // вспышка при ранении
        if (hurtFlash > 0f)
        {
            hurtFlash = Mathf.Max(0f, hurtFlash - dt * 3f);
            float hf = hurtFlash;
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                var block = new MaterialPropertyBlock();
                if (hf > 0f) block.SetColor("_BaseColor", Color.Lerp(r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.gray, new Color(0.9f, 0.1f, 0.1f), hf * 0.6f));
                r.SetPropertyBlock(hf > 0f ? block : null);
            }
        }
    }

    // ================= Разговор =================
    public override Vector3 InteractPoint => transform.position + Vector3.up * 1.3f;
    public override float InteractRange => 3.2f;
    public override bool CanInteract => !IsDead && !IsHidden && StoryDirector.GameRunning && role != VolunteerRole.Protos;
    public override string Prompt => "E — поговорить: " + displayName;
    public override void Interact() { StoryDirector.TalkTo(this); }

    public string NextLine()
    {
        if (lines == null || lines.Length == 0) return "...";
        string l = lines[TalkIndex % lines.Length];
        TalkIndex++;
        return l;
    }

    // Имя над головой и здоровье
    void OnGUI()
    {
        if (IsHidden || model == null || !StoryDirector.GameRunning || StoryDirector.CinematicOn) return;
        Camera cam = Camera.main;
        if (cam == null || PlayerHealth.Local == null) return;
        Vector3 top = transform.position + Vector3.up * (IsDead ? 0.6f : 2.15f);
        float dist = Vector3.Distance(cam.transform.position, top);
        if (dist > 14f) return;
        Vector3 sp = cam.WorldToScreenPoint(top);
        if (sp.z <= 0f) return;
        float x = sp.x, y = Screen.height - sp.y;
        Color old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((14f - dist) / 4f));
        string label = IsDead ? displayName + " (погиб)" : displayName + (string.IsNullOrEmpty(title) ? "" : " · " + title);
        GUI.Label(new Rect(x - 150, y - 22, 300, 22), label, Hud.CenterTiny);
        if (!IsDead && role != VolunteerRole.Herald && HealthFraction < 0.999f)
            Hud.Bar(new Rect(x - 30, y + 1, 60, 5), HealthFraction, new Color(0.85f, 0.25f, 0.2f), null);
        GUI.color = old;
    }
}
