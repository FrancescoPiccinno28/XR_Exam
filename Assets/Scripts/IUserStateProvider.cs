using System;
[Serializable]
// Sorgente di stato utente generica: slider/file oppure sensore
public struct IUserStateProvider
{
   event Action<UserState> OnStateUpdated;
   UserState CurrentState { get; }
}
