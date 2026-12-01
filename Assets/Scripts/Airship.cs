using UnityEngine;

// Дирижабль (просто картинка, без столкновений). Модель собирается из фигур прямо в игре.
//   Конт: тёмно-красная оболочка, герб Конта. Протос: светлая оболочка, бело-синие знамёна.
// Умеет: висеть над площадкой (Dock), прилететь (Arrive), улететь (Depart), спрятаться (Hide).
// Нос модели смотрит по +Z.
public class Airship : MonoBehaviour
{
    public bool protos;
    public Vector3 dock = new Vector3(55f, 9f, -80f);        // где висит над площадкой
    public Vector3 farAway = new Vector3(-240f, 70f, -330f);  // откуда прилетает
    public Vector3 departTo = new Vector3(320f, 90f, -360f);  // куда улетает

    Transform model;
    Transform[] props = new Transform[2];
    Vector3 from, to;
    float t0, dur;
    bool moving, hideAtEnd, easeOut;
    float bobSeed;

    public bool Visible => model != null && model.gameObject.activeSelf;
    public Vector3 Position => transform.position;

    void Awake()
    {
        bobSeed = Random.value * 10f;
        BuildModel();
    }

    void BuildModel()
    {
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        Color canvas = protos ? new Color(0.78f, 0.76f, 0.68f) : new Color(0.38f, 0.22f, 0.17f);
        Color band = protos ? new Color(0.8f, 0.65f, 0.25f) : new Color(0.12f, 0.1f, 0.09f);
        Color flag = protos ? new Color(0.2f, 0.35f, 0.75f) : new Color(0.45f, 0.06f, 0.06f);
        Material mCanvas = Interactable.MakeMat(canvas);
        Material mBand = Interactable.MakeMat(band);
        Material mWood = Interactable.MakeMat(new Color(0.3f, 0.2f, 0.12f));
        Material mIron = Interactable.MakeMat(new Color(0.2f, 0.2f, 0.22f));
        Material mFlag = Interactable.MakeMat(flag);
        Material mWindow = Interactable.MakeMat(new Color(1f, 0.7f, 0.35f), 2.5f);
        Material mCore = Interactable.MakeMat(protos ? new Color(0.4f, 0.7f, 1f) : new Color(0.6f, 0.35f, 1f), 3f);

        const float H = 10f;   // высота оси оболочки над точкой дирижабля
        Interactable.Piece(model, PrimitiveType.Sphere, new Vector3(0f, H, 0f), new Vector3(11f, 9f, 34f), mCanvas);
        foreach (float z in new[] { -10f, 0f, 10f })
        {
            float k = Mathf.Sqrt(1f - (z / 17f) * (z / 17f)) * 1.02f;
            Interactable.Piece(model, PrimitiveType.Cylinder, new Vector3(0f, H, z), new Vector3(11f * k, 0.25f, 9f * k), mBand, new Vector3(90f, 0f, 0f));
        }
        // хвостовое оперение
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, H + 3.5f, -15f), new Vector3(0.3f, 5f, 4.5f), mBand);
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, H - 3.2f, -15f), new Vector3(0.3f, 3.5f, 4f), mBand);
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, H, -15f), new Vector3(9f, 0.3f, 4f), mBand);
        // гондола
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, 2.6f, 0f), new Vector3(4.5f, 2.4f, 13f), mWood);
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, 3.1f, 0f), new Vector3(4.6f, 0.5f, 10f), mWindow);
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, 1.35f, 0f), new Vector3(4.2f, 0.2f, 12.4f), mIron);
        foreach (float x in new[] { -1.8f, 1.8f })
            foreach (float z in new[] { -5f, 5f })
                Interactable.Piece(model, PrimitiveType.Cylinder, new Vector3(x, 5f, z), new Vector3(0.18f, 1.4f, 0.18f), mIron, new Vector3(0f, 0f, x * 5f));
        // двигатели с винтами
        for (int i = 0; i < 2; i++)
        {
            float x = i == 0 ? -4.6f : 4.6f;
            Interactable.Piece(model, PrimitiveType.Cube, new Vector3(x * 0.7f, 3.6f, -4f), new Vector3(Mathf.Abs(x) * 0.6f, 0.25f, 0.6f), mIron);
            Interactable.Piece(model, PrimitiveType.Cylinder, new Vector3(x, 3.6f, -4.5f), new Vector3(1.2f, 1.5f, 1.2f), mIron, new Vector3(90f, 0f, 0f));
            Transform hub = Interactable.Joint(model, "Prop", new Vector3(x, 3.6f, -6.3f));
            Interactable.Piece(hub, PrimitiveType.Cube, Vector3.zero, new Vector3(0.3f, 3.6f, 0.12f), mWood);
            Interactable.Piece(hub, PrimitiveType.Cube, Vector3.zero, new Vector3(3.6f, 0.3f, 0.12f), mWood);
            props[i] = hub;
        }
        // сердце из лайлилиума под гондолой — на нём и летает (чужая технология)
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, 0.9f, 2f), new Vector3(0.7f, 0.9f, 0.7f), mCore, new Vector3(0f, 45f, 0f));
        GameObject lg = new GameObject("CoreLight");
        lg.transform.SetParent(model, false);
        lg.transform.localPosition = new Vector3(0f, 0.3f, 2f);
        Light l = lg.AddComponent<Light>();
        l.type = LightType.Point; l.range = 14f; l.intensity = 3f; l.shadows = LightShadows.None;
        l.color = protos ? new Color(0.5f, 0.75f, 1f) : new Color(0.7f, 0.45f, 1f);
        // знамёна по бокам гондолы
        foreach (float x in new[] { -2.3f, 2.3f })
            Interactable.Piece(model, PrimitiveType.Cube, new Vector3(x, 1.1f, 4f), new Vector3(0.05f, 2.4f, 1.4f), mFlag);
        Interactable.Piece(model, PrimitiveType.Cube, new Vector3(0f, H, 17.2f), new Vector3(1.4f, 1.4f, 0.4f), mFlag);
        // верёвочные лестницы (видно, когда висит у площадки)
        foreach (float x in new[] { -1.5f, 1.5f })
            Interactable.Piece(model, PrimitiveType.Cylinder, new Vector3(x, -3.2f, -3f), new Vector3(0.06f, 4.6f, 0.06f), mWood);

        Interactable.SetLayerRecursive(model.gameObject, 2);
    }

    public void Hide() { moving = false; model.gameObject.SetActive(false); }

    public void Dock()
    {
        moving = false;
        model.gameObject.SetActive(true);
        transform.position = dock;
        transform.rotation = Quaternion.Euler(0f, 35f, 0f);
    }

    public void Arrive(float seconds) => Fly(farAway, dock, seconds, false, true);
    public void Depart(float seconds) => Fly(dock, departTo, seconds, true, false);

    void Fly(Vector3 a, Vector3 b, float seconds, bool hide, bool slowDown)
    {
        model.gameObject.SetActive(true);
        from = a; to = b; t0 = Time.time; dur = Mathf.Max(0.1f, seconds);
        moving = true; hideAtEnd = hide; easeOut = slowDown;
        transform.position = a;
        Vector3 d = b - a; d.y = 0f;
        if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
    }

    void Update()
    {
        if (model == null || !model.gameObject.activeSelf) return;
        float spin = moving ? 900f : 240f;
        foreach (Transform p in props) if (p != null) p.Rotate(0f, 0f, spin * Time.deltaTime, Space.Self);

        if (moving)
        {
            float k = Mathf.Clamp01((Time.time - t0) / dur);
            float e = easeOut ? 1f - (1f - k) * (1f - k) : k * k;   // прилёт — тормозит, отлёт — разгоняется
            Vector3 p = Vector3.Lerp(from, to, e);
            p.y += Mathf.Sin(k * Mathf.PI) * 6f;
            transform.position = p;
            Vector3 d = to - from; d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
            {
                Quaternion want = Quaternion.LookRotation(d);
                if (easeOut && k > 0.75f) want = Quaternion.Euler(0f, 35f, 0f);   // у площадки разворачивается боком
                transform.rotation = Quaternion.Slerp(transform.rotation, want, Time.deltaTime * 0.8f);
            }
            if (k >= 1f)
            {
                moving = false;
                if (hideAtEnd) model.gameObject.SetActive(false);
            }
        }
        else
        {
            // покачивается на ветру
            Vector3 p = transform.position;
            p.y = dock.y + Mathf.Sin(Time.time * 0.5f + bobSeed) * 0.4f;
            if (Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(dock.x, 0f, dock.z)) < 1f) transform.position = p;
        }
    }
}
