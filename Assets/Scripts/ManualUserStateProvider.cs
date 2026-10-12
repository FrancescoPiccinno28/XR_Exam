using UnityEngine;
using System;

public class ManualUserStateProvider : MonoBehaviour, IUserStateProvider
{
   public static ManualUserStateProvider Instance { get; private set; }
   public event Action<UserState> OnStateUpdated;
   public UserState CurrentState { get; private set; }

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

   public void SetState(float focus, float cognitiveLoad, float confidence)
   {
      CurrentState = UserState.Now(focus, cognitiveLoad, confidence);
      OnStateUpdated?.Invoke(CurrentState);
   }
}
