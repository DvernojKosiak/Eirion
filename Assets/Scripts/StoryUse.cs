using UnityEngine;

// Сюжетное действие в мире: подойди и нажми E (заколотить ворота, сесть в лодку, открыть сундук...).
// Отправляет хосту событие сюжета. Видно и доступно только на своём этапе.
public class StoryUse : Interactable
{
    public string prompt = "E — сделать";
    public int eventCode = StoryDirector.EvGate;
    public int eventArg;
    public int fromStage = -1, toStage = 999;     // на каких этапах доступно
    public float range = 3f;
    public bool once = true;
    bool used;
    int usedStage = -1;

    public override Vector3 InteractPoint => transform.position + Vector3.up * 1f;
    public override float InteractRange => range;
    public override bool CanInteract
    {
        get
        {
            int s = StoryDirector.Stage;
            if (s < fromStage || s > toStage) return false;
            return !(once && used && usedStage == s);
        }
    }
    public override string Prompt => prompt;

    public override void Interact()
    {
        used = true;
        usedStage = StoryDirector.Stage;
        CombatFx.Play(CombatFx.Snd.Clang, transform.position, 0.6f, 1f);
        StoryDirector.SendEvent(eventCode, eventArg);
    }
}
