using System;
using UnityEngine;

// Stato dell'utente in un istante: valori 0..1.
[Serializable]
public struct  UserState
{
  public float focus;
  public float cognitiveLoad;
  public float confidence;
  public long timestampUnixMs; // istante del campione (nota: Now() lo scrive in secondi Unix)

  // Crea uno stato con l'istante corrente.
  public static UserState Now(float focus, float cognitiveLoad, float confidence)
  {
    return new UserState
    {
      focus = focus,
      cognitiveLoad = cognitiveLoad,
      confidence = confidence,
      timestampUnixMs = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
    };
  }
}
