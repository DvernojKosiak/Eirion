using System.Collections.Generic;
using UnityEngine;

// То, с чем можно что-то сделать на E: поговорить с добровольцем, прочитать записку, подобрать ячейку.
// Ищет StoryDirector: ближайшее перед глазами в пределах InteractRange.
public abstract class Interactable : MonoBehaviour
{
    public static readonly List<Interactable> All = new List<Interactable>();

    protected virtual void OnEnable() { All.Add(this); }
    protected virtual void OnDisable() { All.Remove(this); }

    public virtual Vector3 InteractPoint => transform.position + Vector3.up;
    public virtual float InteractRange => 3f;
    public virtual bool CanInteract => true;
    public abstract string Prompt { get; }
    public abstract void Interact();

    // Делает все части объекта невидимыми для лучей (слой 2): меч, стрелы и прицел их не видят
    public static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
    }

    static Shader litShader;
    // Материал, созданный прямо в игре (для NPC, дирижабля, записок)
    public static Material MakeMat(Color c, float emission = 0f)
    {
        if (litShader == null)
        {
            litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null) litShader = Shader.Find("Standard");
        }
        Material m = new Material(litShader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (emission > 0f && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * emission);
        }
        return m;
    }

    // Кусок модели без коллайдера
    public static Transform Piece(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        Object.Destroy(p.GetComponent<Collider>());
        p.layer = 2;
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localRotation = Quaternion.Euler(euler);
        p.transform.localScale = scale;
        p.GetComponent<Renderer>().sharedMaterial = mat;
        return p.transform;
    }

    // Пустой узел (сустав)
    public static Transform Joint(Transform parent, string name, Vector3 pos)
    {
        Transform t = new GameObject(name).transform;
        t.gameObject.layer = 2;
        t.SetParent(parent, false);
        t.localPosition = pos;
        return t;
    }
}
