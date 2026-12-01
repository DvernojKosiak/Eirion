using UnityEngine;
using UnityEngine.InputSystem;

// Движение героя: WASD — ходьба, Shift — бег, Пробел — прыжок.
// Ctrl/C — перекат (вперёд на бегу — подкат). Пробел у уступа — залезть (подтянуться на руках).
// Вешается на объект Player вместе с CharacterController.
[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Скорость")]
    public float walkSpeed = 4f;     // обычный шаг
    public float sprintSpeed = 7f;   // бег с Shift

    [Header("Прыжок и гравитация")]
    public float jumpHeight = 1.2f;  // высота прыжка в метрах
    public float gravity = -20f;     // сила притяжения вниз

    [Header("Пинать предметы")]
    public float pushPower = 2f;     // с какой силой толкаем обломки и ресурсы

    [Header("Перекат (Ctrl или C)")]
    public float dodgeSpeed = 11f;
    public float dodgeTime = 0.32f;
    public float dodgeCost = 16f;
    public float slideTime = 0.6f;          // подкат: перекат вперёд на бегу
    public float slideSpeed = 13f;
    public bool IsDodging => Time.time < dodgeUntil - 0.05f;
    public bool IsSliding => sliding && Time.time < dodgeUntil;
    public Vector3 SlideDir => dodgeDir;
    public float SlideLow { get; private set; }  // 0..1 — насколько присел в подкате (для камеры)
    bool sliding;
    float dodgeLen;
    float dodgeUntil, nextDodge;
    Vector3 dodgeDir;

    [Header("Прыжок: удобство")]
    public float coyoteTime = 0.12f;       // сорвался с края — ещё успеваешь прыгнуть
    public float jumpBuffer = 0.12f;       // нажал пробел чуть раньше приземления — прыжок всё равно будет
    public float airControl = 12f;         // насколько можно рулить в воздухе

    [Header("Залезть на уступ")]
    public float ledgeReach = 2.4f;        // до какой высоты уступа над ногами достаёшь руками

    public bool IsClimbing => false;       // лазания по стенам нет (убрано) — оставлено, чтобы не трогать другие скрипты
    public bool IsMantling => mantling;
    public float ClimbPhase => 0f;
    public bool GroundedRecently => Time.time - lastGrounded < 0.2f;   // на ступеньках земля «мигает» — считаем, что стоим
    public float MantleP { get; private set; }       // 0..1 — как далеко залез на уступ
    public float CarrySlow { get; set; } = 1f;       // несёшь тяжёлое — медленнее

    bool mantling;
    float mantleStart, mantleDur;
    Vector3 mantleFrom, mantleUp, mantleTo;
    float lastGrounded = -10f, jumpPressedAt = -10f;

    [Header("Выносливость и падение")]
    public float sprintCost = 8f;      // в секунду бега
    public float jumpCost = 7f;
    public float safeFallSpeed = 13.5f; // быстрее — урон
    public float fallDamage = 6f;

    CharacterController controller;
    PlayerHealth health;
    public float DodgeRoll { get; private set; } // 0..1 — для наклона камеры при перекате
    float verticalVelocity;          // скорость вверх/вниз
    Vector3 pushVel;                 // толчок от удара (тварь отбросила)
    Vector3 hVel;                    // скорость по земле — разгоняется и тормозит, а не дёргается
    public float HorizontalSpeed => hVel.magnitude;
    public bool Grounded => controller != null && controller.isGrounded;
    public float LandKick { get; set; }  // приземлился — насколько сильно (для камеры)
    float staggerUntil;              // после сильного удара ноги заплетаются — медленнее

    // Удар отбросил героя: vel — скорость толчка, stagger — сколько секунд идти медленно
    public void Push(Vector3 vel, float stagger)
    {
        vel.y = 0f;
        pushVel += vel;
        staggerUntil = Mathf.Max(staggerUntil, Time.time + stagger);
    }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    // После смерти/возрождения начинаем с нуля (иначе посчитает падение с прошлого места)
    void OnEnable() { verticalVelocity = 0f; }
    void OnDisable()
    {
        // умер посреди залезания — вернуть тело в обычный режим
        if (mantling && controller != null) controller.enabled = true;
        mantling = false;
    }
    public void ResetFall() { verticalVelocity = 0f; }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        // 1. Читаем клавиши WASD
        Vector2 input = Vector2.zero;
        if (kb.wKey.isPressed) input.y += 1;
        if (kb.sKey.isPressed) input.y -= 1;
        if (kb.dKey.isPressed) input.x += 1;
        if (kb.aKey.isPressed) input.x -= 1;
        input = Vector2.ClampMagnitude(input, 1f); // чтобы по диагонали не было быстрее

        // 2. Направление — относительно того, куда смотрит герой
        Vector3 move = transform.forward * input.y + transform.right * input.x;
        // Бег тратит выносливость. Кончилась — идёшь шагом. С поднятым блоком — медленно.
        if (health == null) health = GetComponent<PlayerHealth>();
        bool sprint = kb.leftShiftKey.isPressed && input.sqrMagnitude > 0.01f &&
                      (health == null || health.UseStamina(sprintCost * Time.deltaTime, true));
        float speed = sprint ? sprintSpeed : walkSpeed;
        if (health != null && health.IsBlocking) speed *= 0.5f;
        if (Time.time < staggerUntil) speed *= 0.4f;

        // Перекат: рывок в сторону движения (или назад), на миг неуязвим
        if ((kb.leftCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame) && Time.time >= nextDodge && controller.isGrounded &&
            (health == null || health.UseStamina(dodgeCost, false)))
        {
            dodgeDir = move.sqrMagnitude > 0.01f ? move.normalized : -transform.forward;
            sliding = input.y > 0.3f;                          // жмёшь вперёд — это подкат, сбивает тварей с ног
            dodgeLen = sliding ? slideTime : dodgeTime;
            dodgeUntil = Time.time + dodgeLen;
            nextDodge = Time.time + dodgeLen + 0.35f;
        }
        if (Time.time < dodgeUntil)
        {
            move = dodgeDir;
            if (sliding)
            {
                float k = 1f - (dodgeUntil - Time.time) / dodgeLen;   // 0..1
                speed = Mathf.Lerp(slideSpeed, walkSpeed * 0.6f, k * k); // разгон, потом тормозит по земле
            }
            else speed = dodgeSpeed;
        }
        DodgeRoll = Time.time < dodgeUntil && !sliding ? 1f - (dodgeUntil - Time.time) / dodgeLen : 0f;
        SlideLow = Mathf.MoveTowards(SlideLow, IsSliding ? 1f : 0f, Time.deltaTime * (IsSliding ? 9f : 4f));

        // 3. Лазание и залезание на уступ — своё движение, обычное в это время не работает
        bool grounded = controller.isGrounded;
        if (grounded) lastGrounded = Time.time;
        if (kb.spaceKey.wasPressedThisFrame) jumpPressedAt = Time.time;
        if (mantling) { UpdateMantle(); return; }

        // пробел у уступа (по грудь — по макушку с вытянутыми руками) — залезаю, а не прыгаю
        if (kb.spaceKey.wasPressedThisFrame && !IsSliding && FindLedge(out Vector3 ledge, 0.6f) && StartMantle(ledge)) return;
        // в воздухе руки дотянулись до края — хватаюсь и залезаю
        if (!grounded && input.y > 0.3f && verticalVelocity < 4f && FindLedge(out Vector3 ledge2, 0.3f) && StartMantle(ledge2)) return;

        // 4. Прыжок и гравитация
        if (grounded && verticalVelocity < 0)
            verticalVelocity = -2f; // слегка прижимаем к земле

        bool canJump = Time.time - lastGrounded <= coyoteTime && verticalVelocity <= 0.5f;   // «койот»: только что сошёл с края — ещё можно
        bool wantJump = Time.time - jumpPressedAt <= jumpBuffer;                          // нажал заранее — прыгну при касании
        if (canJump && wantJump && (health == null || health.UseStamina(jumpCost, false)))
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            jumpPressedAt = -10f; lastGrounded = -10f;
        }
        // отпустил пробел на взлёте — прыжок ниже (короткое нажатие — маленький прыжок)
        if (!grounded && verticalVelocity > 0f && !kb.spaceKey.isPressed) verticalVelocity *= Mathf.Exp(-12f * Time.deltaTime);

        verticalVelocity += gravity * Time.deltaTime;
        speed *= CarrySlow;

        // 4. Двигаем героя
        pushVel = Vector3.Lerp(pushVel, Vector3.zero, 1f - Mathf.Exp(-7f * Time.deltaTime));
        Vector3 wantH = move * speed;
        bool rushing = Time.time < dodgeUntil;
        float accelRate = rushing ? 200f : controller.isGrounded ? (wantH.sqrMagnitude > hVel.sqrMagnitude ? 30f : 24f) : airControl;
        hVel = Vector3.MoveTowards(hVel, wantH, accelRate * Time.deltaTime);
        Vector3 velocity = hVel + pushVel + Vector3.up * verticalVelocity;
        bool wasGrounded = controller.isGrounded;
        float fallSpeed = -verticalVelocity;
        controller.Move(velocity * Time.deltaTime);

        // спуск по лестнице и склону: не «слетать» со ступенек, а идти по ним (прижать к земле, если она рядом)
        if (wasGrounded && !controller.isGrounded && verticalVelocity <= 0f && Time.time >= dodgeUntil)
        {
            Vector3 c = transform.position + controller.center;
            float r = controller.radius * 0.9f;
            float down = HalfHeight - r;
            if (Physics.SphereCast(c, r, Vector3.down, out RaycastHit g, down + 0.55f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && g.normal.y > 0.6f && g.distance > down + 0.01f)
            {
                controller.Move(Vector3.down * (g.distance - down + 0.02f));
                fallSpeed = 0f;
            }
        }

        // 5. Урон от падения: с высоты больше ~4.5 м больно, с 12 м — почти смерть
        if (!wasGrounded && controller.isGrounded && fallSpeed > 3f) LandKick = Mathf.Clamp01(fallSpeed / 14f);
        if (!wasGrounded && controller.isGrounded && fallSpeed > safeFallSpeed && health != null)
            health.TakeDamage((fallSpeed - safeFallSpeed) * fallDamage, "Разбился при падении", false);
    }

    // ------------------------------------------------------------------ лазание

    float HalfHeight => controller.height * 0.5f;
    float FeetY => transform.position.y + controller.center.y - HalfHeight;

    // Можно ли за это цепляться: не тварь, не игрок, не катающийся предмет
    static bool Solid(Collider c)
    {
        if (c == null || c.isTrigger) return false;
        if (c.GetComponentInParent<Enemy>() != null || c.GetComponentInParent<PlayerMovement>() != null) return false;
        Rigidbody rb = c.attachedRigidbody;
        return rb == null || rb.isKinematic;
    }

    // Уступ впереди: верх стены, на который можно встать, на высоте от minH до ledgeReach над ногами
    bool FindLedge(out Vector3 top, float minH)
    {
        top = Vector3.zero;
        Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
        // есть ли перед ногами-грудью препятствие (без него нечего залезать)
        Vector3 low = new Vector3(transform.position.x, FeetY + Mathf.Max(0.35f, minH - 0.1f), transform.position.z);
        if (!Physics.Raycast(low, fwd, out RaycastHit front, controller.radius + 0.6f, ~(1 << 2), QueryTriggerInteraction.Ignore) || !Solid(front.collider)) return false;
        // сверху вниз, чуть за краем
        Vector3 from = front.point + fwd * 0.3f; from.y = FeetY + ledgeReach + 0.3f;
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit down, ledgeReach + 0.3f - minH + 0.05f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
        if (down.normal.y < 0.7f || !Solid(down.collider)) return false;
        float h = down.point.y - FeetY;
        if (h < minH || h > ledgeReach) return false;
        // помещаюсь ли наверху
        Vector3 c = down.point + Vector3.up * (HalfHeight + 0.05f);
        float r = controller.radius * 0.9f;
        if (Physics.CheckCapsule(c + Vector3.up * (HalfHeight - r), c - Vector3.up * (HalfHeight - r - 0.02f), r, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
        // и над головой сейчас ничего, что не даст подняться
        top = down.point;
        return true;
    }

    bool StartMantle(Vector3 top)
    {
        float h = top.y - FeetY;
        if (health != null && !health.UseStamina(h > 1.3f ? 10f : 5f, false)) return false;
        mantling = true;
        mantleStart = Time.time;
        mantleDur = 0.22f + 0.16f * h;               // выше — дольше подтягивается
        mantleFrom = transform.position;
        Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
        mantleTo = top + Vector3.up * (HalfHeight - controller.center.y + 0.04f) + fwd * 0.15f;
        mantleUp = new Vector3(mantleFrom.x, mantleTo.y + 0.05f, mantleFrom.z);
        verticalVelocity = 0f; hVel = Vector3.zero; pushVel = Vector3.zero;
        controller.enabled = false;
        CombatFx.Play(CombatFx.Snd.Thunk, top, 0.35f, 1.4f);
        return true;
    }

    void UpdateMantle()
    {
        float u = Mathf.Clamp01((Time.time - mantleStart) / mantleDur);
        MantleP = u;
        // сначала тело идёт вверх (подтягивается на руках), потом — вперёд на уступ
        Vector3 p = u < 0.6f ? Vector3.Lerp(mantleFrom, mantleUp, Ease(u / 0.6f)) : Vector3.Lerp(mantleUp, mantleTo, Ease((u - 0.6f) / 0.4f));
        transform.position = p;
        PlayerCamera.Sway(new Vector3(u < 0.6f ? 3f : -2f, 0f, 0f));
        if (u >= 1f)
        {
            mantling = false;
            MantleP = 0f;
            controller.enabled = true;
            verticalVelocity = -2f;
            lastGrounded = Time.time;
            LandKick = 0.25f;
        }
    }

    static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    // Unity вызывает это, когда герой во что-то врезается при движении.
    // Если это предмет с физикой (обломок, ресурс) — толкаем его.
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Rigidbody rb = hit.collider.attachedRigidbody;
        if (rb == null || rb.isKinematic) return;
        if (hit.moveDirection.y < -0.3f) return; // стоим сверху — не толкаем
        Vector3 dir = new Vector3(hit.moveDirection.x, 0.2f, hit.moveDirection.z);
        rb.AddForceAtPosition(dir * pushPower, hit.point, ForceMode.Impulse);
    }
}
