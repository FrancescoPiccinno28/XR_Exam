using System;
using UnityEngine;

[Serializable]
public struct  UserState
{
  public float focus;
  public float cognitiveLoad;
  public float confidence;
  public long timestampUnixMs;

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
