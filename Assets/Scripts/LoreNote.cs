using System.Collections.Generic;
using UnityEngine;

// Все записки мира. Текст — здесь, а в сцене лежат только «бумажки» с номером (LoreNote.noteId).
// Найденные запоминаются между запусками (PlayerPrefs), их можно перечитать в дневнике (J).
public static class LoreBook
{
    public class Entry { public string title; public string where; public string text; }

    public static readonly Entry[] Entries =
    {
        new Entry { title = "Летопись Конта: Моррис", where = "донжон, у кристалла", text =
            "Моррис был рабом проситов на Протосе. Когда проситы и радоканцы сцепились в войне, он поднял восстание рабов, " +
            "и первое королевство людей, Радоц, развалилось окончательно.\n\n" +
            "За беглецами вышли корабли. Всех накрыл шторм. Говорят, Моррис удержал корабль руками. На деле он просто не дал " +
            "людям пасть духом, а шторм они переждали у безымянной скалы между Торном и Протосом. Преследователей больше никто не видел.\n\n" +
            "На Торне беглецы основали Конт, и Моррис правил им до самой смерти. В его честь отлили золотую статую. " +
            "Говорят, она до сих пор стоит где-то во дворце." },

        new Entry { title = "Королевский указ о наборе", where = "доска у южных ворот форта", text =
            "«Именем Вердана, короля Конта, хранителя западного Торна.\n\n" +
            "Королевство призывает добровольцев на восстановление пограничной крепости у Раскола. " +
            "Каждому записавшемуся — жалованье серебром за полгода вперёд, оружие и инструмент из королевских складов. " +
            "По окончании работ добровольцы будут доставлены домой королевским дирижаблем.\n\n" +
            "Отказ от службы после записи карается по закону о дезертирстве».\n\n" +
            "Ниже, другим почерком, мелко: «Набор третий. Предыдущие два отряда считать выбывшими. Жалованье не начислять»." },

        new Entry { title = "Раскол и Щит", where = "у колодца во дворе форта", text =
            "Три державы неба — Иония, Аркана и Тиони — испугались силы, которую Эйрион черпал из ядра. " +
            "Они собрали пушку размером со звезду, Чёрный Деструктор, и выстрелили тёмной материей.\n\n" +
            "Планета раскололась, но ядро до сих пор держит обе половины. Восток накрыла тьма.\n\n" +
            "Говорят, Олдруин прыгнул в ядро и силой воли сделал из него Щит. Большие корабли о него разбиваются, " +
            "а мелкие капсулы иногда проскальзывают. Жив ли Олдруин — не знает никто. Но Щит держит." },

        new Entry { title = "Паладины «Потока»", where = "казармы", text =
            "Солдатская байка, записанная на обороте списка караулов:\n\n" +
            "«На Семимилионе, на станции «Поток», силой ядра выращивали паладинов. Они не стареют, не болеют и черпают силу " +
            "ядра даже за тысячу вёрст. Сколько их сделали до Раскола — столько и осталось, новых не будет.\n\n" +
            "Теперь они стерегут самое важное. Нас, понятное дело, к важному не причислили»." },

        new Entry { title = "Каменная табличка гномов", where = "большой зал", text =
            "Резьба грубая, но буквы глубокие, гномьей работы:\n\n" +
            "«Мы — радоканцы. Мы ушли с Протоса, когда пал Радоц, и жили в Красных землях и на Семимилионе. " +
            "Лайлилиум изменил нас, и люди стали звать нас гномами.\n\n" +
            "Потом пришли станции. Нас истребляли, а король в Конте говорил, что ничего не знал. " +
            "Кто выжил — живёт теперь на Торне, без своих городов. Кто не выжил — бродит за Расколом, и это уже не мы»." },

        new Entry { title = "Дневник второго отряда", where = "склад у южных ворот", text =
            "«День первый. Глашатай сказал, что дирижабль вернётся, когда отстроим стены. Нас двенадцать.\n\n" +
            "День третий. Стены не держат. Твари лезут по обрыву, как муравьи. Нас семеро.\n\n" +
            "День пятый. Дирижабль так и не прилетел. Старый Ханс нашёл в подвале чужие сапоги. Мы не первые. Первый отряд даже дневника не оставил.\n\n" +
            "Если ты это читаешь — ты третий. Не жди дирижабля»." },

        new Entry { title = "Бортовой журнал Арканы", where = "упавшая капсула в лесу на западе", text =
            "Надпись на чужом языке, но под ней кто-то из местных старательно вывел перевод углём:\n\n" +
            "«Капсула 7, торговый союз Арканы. Задание: пройти сквозь Щит, взять образцы лайлилиума с края Раскола. " +
            "Сетка Щита сжалась сильнее расчётного. Двигатель потерян. Пилот ранен.\n\n" +
            "Энергоячейку оставляю в гнезде. Если кто найдёт — она подходит к ручному излучателю. Это всё, что я могу сделать»." },

        new Entry { title = "Письмо с печатью Вердана", where = "площадка дирижабля", text =
            "Обронено глашатаем. Сургуч с гербом Конта сломан.\n\n" +
            "«Коменданту дирижабля.\n\n" +
            "Добровольцев у Раскола не забирать. Пусть держат границу, сколько продержатся. " +
            "Дирижабль за ними не присылать, припасы не возить. О численности отряда в сенат не докладывать.\n\n" +
            "— В.»" },
    };

    public const int Letter = 7, ArcanaLog = 6, Diary = 5;

    static HashSet<int> found;
    public static HashSet<int> Found
    {
        get
        {
            if (found == null)
            {
                found = new HashSet<int>();
                int mask = PlayerPrefs.GetInt("Eirion.Lore", 0);
                for (int i = 0; i < Entries.Length; i++) if ((mask & (1 << i)) != 0) found.Add(i);
            }
            return found;
        }
    }

    public static void Unlock(int id)
    {
        if (id < 0 || id >= Entries.Length || Found.Contains(id)) return;
        Found.Add(id);
        int mask = 0;
        foreach (int i in Found) mask |= 1 << i;
        PlayerPrefs.SetInt("Eirion.Lore", mask);
        PlayerPrefs.Save();
    }
}

// Записка, табличка, письмо или энергоячейка, лежащая в мире. E — прочитать (подобрать).
public class LoreNote : Interactable
{
    public enum Look { Parchment, Letter, Tablet, Cell }

    public int noteId;
    public Look look = Look.Parchment;
    public int storyEvent;          // 0 — просто записка; иначе — событие сюжета (см. StoryDirector.Ev*)
    public int visibleFromStage = -1; // в сюжете появляется только с этой главы (-1 — всегда)

    Transform model;
    Light glow;
    bool taken;

    void Awake()
    {
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        model.gameObject.layer = 2;
        switch (look)
        {
            case Look.Letter:
                Piece(model, PrimitiveType.Cube, Vector3.zero, new Vector3(0.26f, 0.015f, 0.18f), MakeMat(new Color(0.86f, 0.8f, 0.64f)), new Vector3(0f, 20f, 0f));
                Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 0.012f, 0f), new Vector3(0.06f, 0.006f, 0.06f), MakeMat(new Color(0.6f, 0.05f, 0.05f)));
                break;
            case Look.Tablet:
                Piece(model, PrimitiveType.Cube, new Vector3(0f, 0.35f, 0f), new Vector3(0.7f, 0.7f, 0.12f), MakeMat(new Color(0.42f, 0.25f, 0.2f)), new Vector3(-12f, 0f, 0f));
                break;
            case Look.Cell:
                Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 0.15f, 0f), new Vector3(0.14f, 0.15f, 0.14f), MakeMat(new Color(0.2f, 0.9f, 1f), 3f));
                Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 0.31f, 0f), new Vector3(0.16f, 0.02f, 0.16f), MakeMat(new Color(0.25f, 0.27f, 0.3f)));
                Piece(model, PrimitiveType.Cylinder, new Vector3(0f, -0.01f, 0f), new Vector3(0.16f, 0.02f, 0.16f), MakeMat(new Color(0.25f, 0.27f, 0.3f)));
                break;
            default:
                Piece(model, PrimitiveType.Cube, Vector3.zero, new Vector3(0.3f, 0.012f, 0.4f), MakeMat(new Color(0.82f, 0.74f, 0.55f)), new Vector3(0f, -15f, 0f));
                Piece(model, PrimitiveType.Cylinder, new Vector3(0f, 0.03f, 0.19f), new Vector3(0.05f, 0.16f, 0.05f), MakeMat(new Color(0.7f, 0.6f, 0.42f)), new Vector3(0f, 75f, 90f));
                break;
        }
        GameObject lg = new GameObject("Glow");
        lg.transform.SetParent(transform, false);
        lg.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        glow = lg.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = look == Look.Cell ? new Color(0.3f, 0.9f, 1f) : new Color(1f, 0.8f, 0.45f);
        glow.range = look == Look.Cell ? 5f : 2.5f;
        glow.intensity = look == Look.Cell ? 2.5f : 1.2f;
        glow.shadows = LightShadows.None;
    }

    bool Visible => !taken && (visibleFromStage < 0 || !StoryDirector.StoryActive || StoryDirector.Stage >= visibleFromStage);

    void Update()
    {
        bool v = Visible;
        if (model.gameObject.activeSelf != v) model.gameObject.SetActive(v);
        if (glow.enabled != v) glow.enabled = v;
        if (v && look == Look.Cell) model.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f);
    }

    public override Vector3 InteractPoint => transform.position + Vector3.up * 0.2f;
    public override float InteractRange => 2.6f;
    public override bool CanInteract => Visible;
    public override string Prompt => look == Look.Cell ? "E — взять энергоячейку" : "E — прочитать: " + LoreBook.Entries[noteId].title;

    public override void Interact()
    {
        LoreBook.Unlock(noteId);
        if (look == Look.Cell)
        {
            taken = true;   // ячейку забирают, записки остаются на месте
            PlayerHotbar hb = PlayerHealth.Local != null ? PlayerHealth.Local.GetComponent<PlayerHotbar>() : null;
            if (hb != null) hb.Give(Tool.Blaster);
        }
        StoryDirector.ShowNote(noteId);
        if (storyEvent != 0) StoryDirector.SendEvent(storyEvent, noteId);
    }
}
