using System;

// Dati di un singolo tiro, raccolti da ShotLogger (Step 15).
// Nota: e' diverso da ArrowAimController.ShotRecord (struct annidata usata solo per la mira).
[Serializable]
public class ShotRecord
{
    public int shotNumber;
    public string timestamp;
    public float prepTime;
    public int score;
    public string outcome;
    public bool hitTarget;
    public float distanceFromCenter;
    public float localX;
    public float localY;
    public float focusLevel;
    public float cognitiveLoad;
}
