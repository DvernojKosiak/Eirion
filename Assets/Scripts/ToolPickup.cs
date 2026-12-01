using UnityEngine;

// Инструмент или оружие, лежащее в мире. E — взять (попадёт на панель внизу).
// Найденные в мире вещи каждый игрок берёт себе сам (у друга останется своя).
// Выброшенное (X) — падает перед героем и лежит, пока не подберёшь.
public class ToolPickup : Interactable
{
    public Tool tool = Tool.Hammer;
    public bool dropped;          // выброшено игроком (а не лежало в мире)

    Transform model;
    Light glow;
    bool taken;

    public static ToolPickup Drop(Tool t, Vector3 at, Vector3 velocity)
    {
        GameObject go = new GameObject("Dropped_" + t);
        go.transform.position = at;
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 80f);
        ToolPickup p = go.AddComponent<ToolPickup>();
        p.tool = t;
        p.dropped = true;
        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.size = new Vector3(0.25f, 1f, 0.25f);
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 3f;
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 4f;
        return p;
    }

    void Start()   // не Awake: у выброшенной вещи поля задаются сразу после AddComponent
    {
        model = Joint(transform, "Model", Vector3.zero);
        BuildModel(model, tool);
        SetLayerRecursive(model.gameObject, 2);
        if (!dropped)
        {
            GameObject lg = new GameObject("Glow");
            lg.transform.SetParent(transform, false);
            lg.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            glow = lg.AddComponent<Light>();
            glow.type = LightType.Point; glow.color = new Color(1f, 0.85f, 0.6f); glow.range = 2.5f; glow.intensity = 0.8f;
            glow.shadows = LightShadows.None;
        }
    }

    // Простая модель вещи: рукоять вдоль локального Y, «рабочая часть» сверху
    public static void BuildModel(Transform m, Tool t)
    {
        Material wood = MakeMat(new Color(0.36f, 0.25f, 0.14f)), iron = MakeMat(new Color(0.5f, 0.52f, 0.55f)), dark = MakeMat(new Color(0.15f, 0.15f, 0.17f));
        switch (t)
        {
            case Tool.Sword:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.15f, 0f), new Vector3(0.05f, 0.3f, 0.05f), wood);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.32f, 0f), new Vector3(0.28f, 0.04f, 0.06f), iron);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.8f, 0f), new Vector3(0.07f, 0.9f, 0.02f), iron);
                break;
            case Tool.Axe:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(0.05f, 0.9f, 0.05f), wood);
                Piece(m, PrimitiveType.Cube, new Vector3(0.12f, 0.82f, 0f), new Vector3(0.22f, 0.2f, 0.03f), iron);
                break;
            case Tool.Pickaxe:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.45f, 0f), new Vector3(0.05f, 0.9f, 0.05f), wood);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.88f, 0f), new Vector3(0.6f, 0.06f, 0.05f), iron, new Vector3(0f, 0f, 8f));
                break;
            case Tool.Hammer:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.35f, 0f), new Vector3(0.05f, 0.7f, 0.05f), wood);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.72f, 0f), new Vector3(0.24f, 0.12f, 0.12f), iron);
                break;
            case Tool.Bow:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f), new Vector3(0.04f, 0.5f, 0.04f), wood);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.9f, 0.08f), new Vector3(0.04f, 0.4f, 0.04f), wood, new Vector3(-25f, 0f, 0f));
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.1f, 0.08f), new Vector3(0.04f, 0.4f, 0.04f), wood, new Vector3(25f, 0f, 0f));
                break;
            case Tool.Staff:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.7f, 0f), new Vector3(0.05f, 1.4f, 0.05f), wood);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 1.48f, 0f), new Vector3(0.12f, 0.2f, 0.12f), MakeMat(new Color(0.6f, 0.35f, 1f), 3f), new Vector3(0f, 45f, 0f));
                break;
            case Tool.Blaster:
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(0.08f, 0.24f, 0.1f), dark);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0.15f), new Vector3(0.1f, 0.12f, 0.4f), dark);
                Piece(m, PrimitiveType.Cube, new Vector3(0f, 0.25f, 0.05f), new Vector3(0.11f, 0.06f, 0.08f), MakeMat(new Color(0.2f, 0.9f, 1f), 3f));
                break;
        }
    }

    void Update()
    {
        if (model != null && model.gameObject.activeSelf == taken) model.gameObject.SetActive(!taken);
        if (glow != null) glow.enabled = !taken;
    }

    PlayerHotbar LocalHotbar => PlayerHealth.Local != null ? PlayerHealth.Local.GetComponent<PlayerHotbar>() : null;

    public override Vector3 InteractPoint => transform.position + Vector3.up * 0.4f;
    public override float InteractRange => 2.6f;
    public override bool CanInteract
    {
        get
        {
            if (taken) return false;
            PlayerHotbar hb = LocalHotbar;
            return hb != null && !hb.Has(tool);
        }
    }
    public override string Prompt => "E — взять: " + PlayerHotbar.NameOf(tool);

    public override void Interact()
    {
        PlayerHotbar hb = LocalHotbar;
        if (hb == null) return;
        hb.Give(tool);
        CombatFx.Play(CombatFx.Snd.Clang, transform.position, 0.5f, 1.3f);
        taken = true;
        if (dropped) Destroy(gameObject);
    }
}
