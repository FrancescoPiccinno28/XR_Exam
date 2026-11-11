using System;

// Il "contratto" che la policy invia al dispatcher (Step 6). Tutti i campi esistono gia' ora
// anche se alcuni (peripheralAttenuation, notificationDistraction, notificationCount) restano a
// 0 fino allo Step 8: definirli subito evita di dover ritoccare la firma dell'evento piu' avanti.
[Serializable]
public struct AdaptiveOutput
{
    public AttentionProfile profile;
    public float attentionLevel;
    public float blurWeight;
    public float distractionIntensity;
    public float peripheralAttenuation;
    public float notificationDistraction;
    public int notificationCount;

    // Aiuti all'utente (piu' alti nel profilo Support, ridotti in Challenge).
    public float targetSaliency;   // 0..1: evidenza del bersaglio (contorno luminoso pulsante)
    public float reticleScale;     // moltiplicatore della dimensione del mirino (1 = normale)
    public float trajectoryGuide;  // 0..1: traiettoria prevista + punto d'impatto + freccia di correzione
}
