using System.Collections.Generic;
using UnityEngine;

// ДРАКОН с Тёмной половины (часть класса Enemy — так по нему работает всё оружие: меч, стрелы, магия, бластер, броски).
// Летает кругами над фортом, выбирает жертву (игрока, добровольца или дом в деревне), пикирует и поливает огнём,
// потом снова набирает высоту. Крылья — это его «руки»: отруби или прострели крыло (или сбей ему 2/3 здоровья) —
// дракон рухнет на землю и будет драться пешком: кусать и жечь вблизи.
// Думает только хост; остальные видят копию (положение приходит по сети, крылья машут сами).
public partial class Enemy
{
    enum DragonState { Rise, Circle, Dive, Climb, Land, Ground }
    DragonState dState = DragonState.Rise;
    float dStateUntil, dCircleAngle, nextBreathTick, breathUntil, nextBite, flapPhase, dPitch, dBank;
    Vector3 dVel, dTarget, lastDragonPos;
    ulong dTargetOwner = Net.NoOne;
    bool dGrounded;
    float fxBreathUntil;
    Vector3 fxBreathAt;

    const float CruiseAltitude = 30f;
    static readonly Vector3 FortCenter = new Vector3(0f, 0f, 10f);

    bool WingLost => Lost(BodyPartType.ArmL) || Lost(BodyPartType.ArmR);
    public bool DragonFlying => kind == EnemyKind.Dragon && !DragonOnGround;
    bool DragonOnGround
    {
        get
        {
            if (Simulated) return dGrounded;
            return Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, 1.6f, ~(1 << 2), QueryTriggerInteraction.Ignore);
        }
    }

    Vector3 Mouth
    {
        get
        {
            BodyPart h = parts != null ? parts[(int)BodyPartType.Head] : null;
            if (h != null && !h.lost) return h.transform.TransformPoint(new Vector3(0f, 1.0f, 1.45f));
            return transform.position + Vector3.up * 2f + transform.forward * 3f;
        }
    }

    // ---------- Мозги (хост) ----------
    void DragonThink(List<EnemyManager.PlayerInfo> players)
    {
        float dt = Time.deltaTime;
        if (cc != null && cc.enabled && dState != DragonState.Ground) cc.enabled = false;

        // ранен или без крыла — садится
        if ((WingLost || HealthFraction < 0.34f) && dState != DragonState.Land && dState != DragonState.Ground)
        {
            dState = DragonState.Land;
            breathUntil = 0f;
            EnemyManager.Impact(transform.position, 1f);
        }

        switch (dState)
        {
            case DragonState.Rise:
                Fly(new Vector3(transform.position.x * 0.7f, CruiseAltitude + 8f, 120f), 16f, dt, false);
                if (transform.position.y > CruiseAltitude) { dState = DragonState.Circle; dStateUntil = Time.time + Random.Range(5f, 8f); Roar(); }
                break;

            case DragonState.Circle:
            {
                dCircleAngle += dt * 0.35f;
                Vector3 goal = FortCenter + new Vector3(Mathf.Sin(dCircleAngle), 0f, Mathf.Cos(dCircleAngle)) * 55f + Vector3.up * CruiseAltitude;
                Fly(goal, 17f, dt);
                if (Time.time >= dStateUntil && PickDragonTarget(players))
                {
                    dState = DragonState.Dive;
                    dStateUntil = Time.time + 9f;
                    Roar();
                }
                break;
            }

            case DragonState.Dive:
            {
                Vector3 tp = CurrentTargetPos(players);
                Vector3 flat = tp - transform.position; flat.y = 0f;
                // заходит на цель сверху-сзади, на высоте ~8 м
                Vector3 goal = tp + Vector3.up * 8f + (flat.sqrMagnitude > 1f ? flat.normalized * 6f : Vector3.zero);
                Fly(goal, 21f, dt);
                float dist = Vector3.Distance(Mouth, tp);
                if (dist < 26f && Time.time > breathUntil - 2f) breathUntil = Time.time + 1.6f;
                if (Time.time < breathUntil) Breathe(tp, players, 9f);
                if (flat.magnitude < 5f || Time.time >= dStateUntil)
                {
                    dState = DragonState.Climb;
                    dStateUntil = Time.time + 3.5f;
                    breathUntil = 0f;
                }
                break;
            }

            case DragonState.Climb:
            {
                Vector3 fwd = dVel; fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.1f) fwd = transform.forward;
                Fly(transform.position + fwd.normalized * 30f + Vector3.up * 14f, 19f, dt);
                if (Time.time >= dStateUntil || transform.position.y > CruiseAltitude)
                {
                    dState = DragonState.Circle;
                    dStateUntil = Time.time + Random.Range(4f, 8f);
                    dCircleAngle = Mathf.Atan2(transform.position.x - FortCenter.x, transform.position.z - FortCenter.z);
                }
                break;
            }

            case DragonState.Land:
            {
                float ground = GroundBelow(transform.position);
                Vector3 goal = new Vector3(transform.position.x, ground, transform.position.z) + dVel.normalized * 4f;
                goal.y = ground;
                dVel = Vector3.MoveTowards(dVel, (goal - transform.position).normalized * 9f + Vector3.down * 6f, 25f * dt);
                transform.position += dVel * dt;
                if (transform.position.y <= ground + 0.15f)
                {
                    transform.position = new Vector3(transform.position.x, ground + 0.05f, transform.position.z);
                    dState = DragonState.Ground;
                    dGrounded = true;
                    dVel = Vector3.zero;
                    if (cc == null) cc = gameObject.AddComponent<CharacterController>();
                    cc.radius = 1.2f; cc.height = 3f; cc.center = new Vector3(0f, 1.5f, 0f); cc.stepOffset = 0.6f;
                    cc.enabled = true;
                    EnemyManager.Impact(transform.position, 1.6f);
                    Roar();
                }
                break;
            }

            case DragonState.Ground:
                GroundFight(players, dt);
                break;
        }
        if (transform.position.y < -25f) Health = 0f;
        lastPos = transform.position;
    }

    void Fly(Vector3 goal, float spd, float dt, bool clamp = true)
    {
        Vector3 want = (goal - transform.position);
        want = want.sqrMagnitude > 0.01f ? want.normalized * spd : Vector3.zero;
        dVel = Vector3.MoveTowards(dVel, want, 14f * dt);
        Vector3 p = transform.position + dVel * dt;
        float g = GroundBelow(p);
        if (clamp && p.y < g + 3f) { p.y = g + 3f; if (dVel.y < 0f) dVel.y = 0f; }   // не врезается в землю
        transform.position = p;
        Vector3 f = dVel; f.y = 0f;
        if (f.sqrMagnitude > 0.5f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(f), 90f * dt);
    }

    static float GroundBelow(Vector3 p)
    {
        if (Physics.Raycast(new Vector3(p.x, 80f, p.z), Vector3.down, out RaycastHit h, 120f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<Enemy>() == null) return h.point.y;
        }
        return 0f;
    }

    bool PickDragonTarget(List<EnemyManager.PlayerInfo> players)
    {
        var alive = new List<EnemyManager.PlayerInfo>();
        foreach (var p in players) if (p.transform != null && !p.dead) alive.Add(p);
        if (alive.Count > 0 && Random.value < 0.8f)
        {
            var p = alive[Random.Range(0, alive.Count)];
            dTargetOwner = p.ownerId;
            dTarget = p.transform.position;
            return true;
        }
        // иначе — дом в деревне (или любая постройка)
        BuildPiece best = null;
        foreach (BuildPiece bp in BuildPiece.All) if (bp != null && bp.village && (best == null || Random.value < 0.15f)) best = bp;
        if (best == null && alive.Count == 0) return false;
        dTargetOwner = Net.NoOne;
        dTarget = best != null ? best.Center : alive[0].transform.position;
        return true;
    }

    Vector3 CurrentTargetPos(List<EnemyManager.PlayerInfo> players)
    {
        if (dTargetOwner != Net.NoOne)
            foreach (var p in players)
                if (p.ownerId == dTargetOwner && p.transform != null && !p.dead) { dTarget = p.transform.position + Vector3.up; break; }
        return dTarget;
    }

    // Огонь из пасти: конус ~20 м. Жжёт людей, добровольцев и постройки
    void Breathe(Vector3 at, List<EnemyManager.PlayerInfo> players, float damage)
    {
        if (Time.time < nextBreathTick) return;
        nextBreathTick = Time.time + 0.25f;
        Vector3 m = Mouth;
        Vector3 dir = (at - m).normalized;
        EnemyManager.Impact(m + dir * 16f, 0.4f, id, 3);   // картинка у всех
        foreach (var p in players)
        {
            if (p.transform == null || p.dead) continue;
            Vector3 v = p.transform.position + Vector3.up - m;
            if (v.magnitude < 22f && Vector3.Angle(v, dir) < 18f) EnemyManager.HurtPlayer(p.ownerId, damage, id);
        }
        int burned = 0;
        foreach (BuildPiece bp in new List<BuildPiece>(BuildPiece.All))
        {
            if (bp == null || burned >= 3) continue;
            Vector3 v = bp.Center - m;
            if (v.magnitude < 20f && Vector3.Angle(v, dir) < 15f) { BuildingManager.Damage(bp, buildingDamage * 0.3f); burned++; }
        }
    }

    void GroundFight(List<EnemyManager.PlayerInfo> players, float dt)
    {
        EnemyManager.PlayerInfo target = null;
        float best = float.MaxValue;
        foreach (var p in players)
        {
            if (p.transform == null || p.dead) continue;
            float d = Vector3.Distance(p.transform.position, transform.position);
            if (d < best) { best = d; target = p; }
        }
        Vector3 goal = target != null && best < aggroRange ? target.transform.position : new Vector3(0f, 0f, -105f);
        Vector3 to = goal - transform.position; to.y = 0f;
        float dist = to.magnitude;
        Vector3 dir = dist > 0.01f ? to / dist : transform.forward;
        float spd = speed * (Lost(BodyPartType.LegL) || Lost(BodyPartType.LegR) ? 0.4f : 1f);

        if (target != null && dist < attackRange + 1.2f)
        {
            spd = 0f;
            if (Time.time >= nextBite)
            {
                nextBite = Time.time + attackCooldown;
                lunge = 1f;
                if (Vector3.Angle(transform.forward, to) < 60f) EnemyManager.HurtPlayer(target.ownerId, playerDamage, id);
                CombatFx.Play(CombatFx.Snd.FleshHeavy, transform.position + transform.forward * 3f, 1f, 0.6f);
            }
        }
        else if (target != null && dist < 16f && Time.time >= nextAttack)
        {
            nextAttack = Time.time + 5f;
            breathUntil = Time.time + 1.2f;
        }
        if (Time.time < breathUntil && target != null) { spd = 0f; Breathe(target.transform.position + Vector3.up, players, 7f); }

        // на пути постройка — ломает её
        if (spd > 0f && Physics.SphereCast(transform.position + Vector3.up * 1.5f, 1f, dir, out RaycastHit hit, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            BuildPiece bp = hit.collider.GetComponentInParent<BuildPiece>();
            if (bp != null && Time.time >= nextBite) { nextBite = Time.time + attackCooldown; lunge = 1f; BuildingManager.Damage(bp, buildingDamage); spd = 0f; }
        }

        verticalVelocity = cc.isGrounded ? -2f : verticalVelocity - 20f * dt;
        cc.Move((dir * spd + Vector3.up * verticalVelocity) * dt);
        if (to.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 120f * dt);
    }

    void Roar() { CombatFx.Play(CombatFx.Snd.Boom, transform.position, 1f, 0.35f); }

    // ---------- Удар по дракону (хост) ----------
    void DragonHit(HitInfo h, ulong attacker)
    {
        lastAttacker = attacker;
        Vector3 dir = h.dir.sqrMagnitude > 0.01f ? h.dir.normalized : -transform.forward;
        lastHitDir = dir;
        BodyPartType part = h.part;
        if (part == BodyPartType.Sack || Lost(part)) part = BodyPartType.Torso;
        float mul = part == BodyPartType.Head ? 1.6f : BodyPart.IsLeg(part) ? 0.8f : 1f;
        float dmg = h.damage * mul;
        if (h.type == HitType.Fire) dmg *= 0.3f;          // огня он не боится
        Health -= dmg;
        HealthFraction = Mathf.Max(0f, Health / maxHealth);
        flash = 1f;
        int callout = part == BodyPartType.Head ? Callout.Head : Callout.None;
        if (part != BodyPartType.Torso)
        {
            partHp[(int)part] -= dmg;
            if ((BodyPart.IsArm(part) || BodyPart.IsLeg(part)) && partHp[(int)part] <= 0f && !Lost(part))
            {
                LostMask |= 1 << (int)part;
                DetachPart(part, dir);
                callout = BodyPart.IsArm(part) ? Callout.Arm : Callout.Leg;
            }
        }
        EnemyManager.React(this, (int)part, dir, 0.25f, attacker, callout);
    }

    // ---------- Картинка (у всех) ----------
    public void DragonBreathFx(Vector3 at)
    {
        fxBreathUntil = Time.time + 0.3f;
        fxBreathAt = at;
        CombatFx.Play(CombatFx.Snd.Sizzle, Mouth, 0.8f, 0.6f);
    }

    void DragonVisual()
    {
        float dt = Time.deltaTime;
        bool ground = DragonOnGround;
        Vector3 moved = (transform.position - lastDragonPos) / Mathf.Max(dt, 0.0001f);
        lastDragonPos = transform.position;
        lunge = Mathf.MoveTowards(lunge, 0f, dt * 3f);

        flapPhase += dt * (ground ? 0f : moved.y > 1f ? 9f : 5f);
        float flap = ground ? 55f : Mathf.Sin(flapPhase) * 38f + (moved.y < -3f ? 25f : 0f);   // пикирует — крылья прижаты
        SetPart(BodyPartType.ArmL, Quaternion.Euler(0f, ground ? 30f : 0f, -flap));
        SetPart(BodyPartType.ArmR, Quaternion.Euler(0f, ground ? -30f : 0f, flap));
        BendPart(BodyPartType.ArmL, Quaternion.Euler(0f, ground ? 120f : 0f, ground ? 0f : -Mathf.Sin(flapPhase - 0.8f) * 25f));
        BendPart(BodyPartType.ArmR, Quaternion.Euler(0f, ground ? -120f : 0f, ground ? 0f : Mathf.Sin(flapPhase - 0.8f) * 25f));

        Vector3 flat = moved; flat.y = 0f;
        walkPhase += (ground ? flat.magnitude : 0f) * dt * 1.6f;
        float legSwing = ground ? Mathf.Sin(walkPhase) * 28f * Mathf.Clamp01(flat.magnitude / 2f) : 55f;
        SetPart(BodyPartType.LegL, Quaternion.Euler(legSwing, 0f, 0f));
        SetPart(BodyPartType.LegR, Quaternion.Euler(ground ? -legSwing : 55f, 0f, 0f));
        bool breathing = Time.time < fxBreathUntil;
        SetPart(BodyPartType.Head, Quaternion.Euler(breathing ? 25f : -10f + Mathf.Sin(Time.time * 1.3f) * 6f - lunge * 30f, 0f, 0f));

        // наклон тела: нос вниз в пике, крен в повороте
        float wantPitch = ground ? 0f : Mathf.Clamp(-moved.y * 2.2f, -30f, 40f);
        Vector3 localVel = transform.InverseTransformDirection(moved);
        float wantBank = ground ? 0f : Mathf.Clamp(-localVel.x * 2f, -35f, 35f);
        dPitch = Mathf.Lerp(dPitch, wantPitch, 3f * dt);
        dBank = Mathf.Lerp(dBank, wantBank, 3f * dt);
        visual.localRotation = Quaternion.Euler(dPitch, 0f, dBank);
        visual.localPosition = new Vector3(0f, ground ? 0f : Mathf.Sin(flapPhase) * 0.4f, lunge * 1.2f);
        visual.localScale = Vector3.one;

        // огонь из пасти
        if (breathing)
        {
            Vector3 m = Mouth;
            for (int i = 0; i < 4; i++)
            {
                float k = Random.value;
                Vector3 p = Vector3.Lerp(m, fxBreathAt, k) + Random.insideUnitSphere * (0.3f + k * 2.2f);
                CombatFx.Flame(p, 0.8f + k * 2.2f);
            }
        }

        // белая вспышка от ударов
        if (renderers == null || flash <= 0f) return;
        flash = Mathf.Max(0f, flash - dt * 4f);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            renderers[i].GetPropertyBlock(block);
            block.SetColor("_BaseColor", Color.Lerp(baseColors[i], Color.white, flash));
            renderers[i].SetPropertyBlock(block);
        }
    }

    void SetPart(BodyPartType t, Quaternion extra)
    {
        BodyPart p = parts != null ? parts[(int)t] : null;
        if (p == null || p.lost) return;
        p.transform.localRotation = Quaternion.Slerp(p.transform.localRotation, p.baseRotation * extra, 10f * Time.deltaTime);
    }

    void BendPart(BodyPartType t, Quaternion rot)
    {
        BodyPart p = parts != null ? parts[(int)t] : null;
        if (p == null || p.lost || p.bend == null) return;
        p.bend.localRotation = Quaternion.Slerp(p.bend.localRotation, rot, 8f * Time.deltaTime);
    }
}
