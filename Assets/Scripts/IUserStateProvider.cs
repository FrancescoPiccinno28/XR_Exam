using System;

// Sorgente di stato utente generica (slider manuali, file/sensore simulato, sequenza di test
// riproducibile...). Deve essere un'INTERFACCIA (non una struct) perche' AdaptivePolicyManager
// deve poter tenere un riferimento polimorfico al provider "attivo in questo momento" e
// scambiarlo a runtime (PlayerStateController.SetMode) senza sapere quale implementazione
// concreta sta usando.
public interface IUserStateProvider
{
    event Action<UserState> OnStateUpdated;
    UserState CurrentState { get; }
}
