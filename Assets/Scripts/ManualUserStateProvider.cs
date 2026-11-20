using UnityEngine;
using System;

// Sorgente dello stato in modalita' Manuale: i valori arrivano dagli slider dell'operatore.
public class ManualUserStateProvider : MonoBehaviour, IUserStateProvider
{
   public static ManualUserStateProvider Instance { get; private set; }
   public event Action<UserState> OnStateUpdated;
   public UserState CurrentState { get; private set; }

   // Creato all'avvio, prima della scena, e mantenuto tra le scene.
   [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
   static void BootStrap()
   {
      GameObject go = new GameObject("ManualUserStateProvider");
      DontDestroyOnLoad(go);
      go.AddComponent<ManualUserStateProvider>();
   }

   void Awake()
   {
      if (Instance != null && Instance != this)
      {
         Destroy(gameObject);
         return;
      }

      Instance = this;
      CurrentState = UserState.Now(0f,0f,1f);
   }

   // Chiamato da PlayerStateController quando l'operatore sposta uno slider.
   public void SetState(float focus, float cognitiveLoad, float confidence)
   {
      CurrentState = UserState.Now(focus, cognitiveLoad, confidence);
      OnStateUpdated?.Invoke(CurrentState);
   }
}
