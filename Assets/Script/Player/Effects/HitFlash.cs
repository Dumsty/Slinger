using UnityEngine;
using Unity.Netcode;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// Flashes the player's character model red when they take damage, so
/// everyone looking at them (including the attacker) sees the hit.
/// Health.ApplyDamage runs on the server and calls TriggerFlash, which is
/// broadcast to every client with a ClientRpc.
///
/// The whole wizard model is tinted and given a red glow, then it fades
/// back. Only colours change: renderers are never enabled or disabled
/// here, so invisibility/vanish keep hiding the model exactly as before.
/// </summary>
public class HitFlash : NetworkBehaviour
{
    [Tooltip("Optional. Leave empty to flash every visible part of the character model.")]
    public Renderer playerRenderer;
    public Color flashColor = Color.red;
    [Tooltip("How long the model stays fully red before fading back.")]
    public float flashDuration = 0.15f;
    [Tooltip("How long the fade back to normal takes.")]
    public float fadeDuration = 0.25f;
    [Tooltip("Strength of the red glow, so the flash shows even on dark robes.")]
    public float glowStrength = 1.2f;

    const int HandLayer = 30; // FirstPersonHand: cards in hand, never flash these

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    class Slot
    {
        public Material mat;
        public bool hasBase, hasColor, hasEmission, hadEmissionKeyword;
        public Color baseColor, color, emission;
    }

    readonly List<Slot> slots = new List<Slot>();
    readonly List<Material> owned = new List<Material>();
    bool collected;
    Coroutine running;

    public void TriggerFlash()
    {
        FlashClientRpc();
    }

    [ClientRpc]
    void FlashClientRpc()
    {
        // Restart the flash if it's already mid-flash from a very recent hit.
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(DoFlash());
    }

    // Collected on the first hit rather than in Awake, because the wizard
    // model and its materials are fully set up by then.
    void Collect()
    {
        collected = true;
        slots.Clear();

        PlayerInvisibility inv = GetComponent<PlayerInvisibility>();
        Renderer capsule = inv != null ? inv.capsuleRenderer : null;

        List<Renderer> targets = new List<Renderer>();
        if (playerRenderer != null && playerRenderer.enabled)
        {
            targets.Add(playerRenderer);
        }
        else
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                if (r == capsule) continue;
                if (r.gameObject.layer == HandLayer) continue;
                if (r.GetComponentInParent<Card>(true) != null) continue;
                if (r.GetComponentInParent<Camera>(true) != null) continue;
                if (r.GetComponent<TMPro.TMP_Text>() != null) continue; // text, e.g. the name tag over the head
                targets.Add(r);
            }
        }

        foreach (Renderer r in targets)
        {
            // .materials gives this player its own copies, so a flash on one
            // player never tints another player sharing the same material.
            Material[] mats = r.materials;
            foreach (Material m in mats)
            {
                if (m == null) continue;
                owned.Add(m);

                Slot s = new Slot { mat = m };
                s.hasBase = m.HasProperty(BaseColorId);
                s.hasColor = m.HasProperty(ColorId);
                s.hasEmission = m.HasProperty(EmissionId);
                if (s.hasBase) s.baseColor = m.GetColor(BaseColorId);
                if (s.hasColor) s.color = m.GetColor(ColorId);
                if (s.hasEmission)
                {
                    s.emission = m.GetColor(EmissionId);
                    s.hadEmissionKeyword = m.IsKeywordEnabled("_EMISSION");
                }
                if (s.hasBase || s.hasColor || s.hasEmission) slots.Add(s);
            }
        }
    }

    IEnumerator DoFlash()
    {
        if (!collected) Collect();
        if (slots.Count == 0) yield break;

        foreach (Slot s in slots)
            if (s.mat != null && s.hasEmission) s.mat.EnableKeyword("_EMISSION");

        Apply(1f);
        yield return new WaitForSeconds(flashDuration);

        float t = 0f;
        while (t < fadeDuration)
        {
            t += Time.deltaTime;
            Apply(1f - Mathf.Clamp01(t / Mathf.Max(0.01f, fadeDuration)));
            yield return null;
        }

        Restore();
        running = null;
    }

    void Apply(float amount)
    {
        // Tint towards a light red (the texture multiplies with it) and add
        // a red glow on top so it reads even on dark parts of the model.
        Color tint = new Color(flashColor.r, flashColor.g * 0.25f + 0.2f, flashColor.b * 0.25f + 0.2f);
        Color glow = flashColor * glowStrength * amount;

        foreach (Slot s in slots)
        {
            if (s.mat == null) continue;
            if (s.hasBase) s.mat.SetColor(BaseColorId, Color.Lerp(s.baseColor, s.baseColor * tint, amount));
            if (s.hasColor) s.mat.SetColor(ColorId, Color.Lerp(s.color, s.color * tint, amount));
            if (s.hasEmission) s.mat.SetColor(EmissionId, s.emission + glow);
        }
    }

    void Restore()
    {
        foreach (Slot s in slots)
        {
            if (s.mat == null) continue;
            if (s.hasBase) s.mat.SetColor(BaseColorId, s.baseColor);
            if (s.hasColor) s.mat.SetColor(ColorId, s.color);
            if (s.hasEmission)
            {
                s.mat.SetColor(EmissionId, s.emission);
                if (!s.hadEmissionKeyword) s.mat.DisableKeyword("_EMISSION");
            }
        }
    }

    void OnDisable()
    {
        if (running != null) { StopCoroutine(running); running = null; }
        Restore();
    }

    public override void OnDestroy()
    {
        foreach (Material m in owned)
            if (m != null) Destroy(m);
        owned.Clear();
        base.OnDestroy();
    }
}
