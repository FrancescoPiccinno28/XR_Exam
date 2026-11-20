using System;

// Parametri calcolati dalla policy e inviati al ParameterDispatcher.
[Serializable]
public struct AdaptiveOutput
{
    public AttentionProfile profile;
    public float attentionLevel;   // livello misurato, per i log

    // Interferenza (peripheralAttenuation e' la vignettatura del Support)
    public float blurWeight;
    public float distractionIntensity;
    public float peripheralAttenuation;
    public float notificationDistraction;
    public int notificationCount;

    // Aiuti all'utente (attivi soprattutto in Support)
    public float targetSaliency;   // 0..1: evidenza del bersaglio (contorno luminoso pulsante)
    public float reticleScale;     // moltiplicatore della dimensione del mirino (1 = normale)
    public float trajectoryGuide;  // 0..1: traiettoria prevista + punto d'impatto + freccia di correzione
}
