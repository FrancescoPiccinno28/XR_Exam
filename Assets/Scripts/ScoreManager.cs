using UnityEngine;

public class ScoreManager : MonoBehaviour
{

    public static ScoreManager Instance{get; private set;}

    int totalScore;

    void Awake()
    {
        if(Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;


    }
    public void RegisterHit(int score, bool hitTarget, float distanceFromCenter, float localX, float localY, float prepTime)
    {
        totalScore += score;
        Debug.Log($"[Archery] Colpo: {score} punti (totale {totalScore})");
    }    
}
