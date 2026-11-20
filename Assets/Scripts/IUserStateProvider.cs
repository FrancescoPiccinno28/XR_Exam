using System;

// Sorgente dello stato dell'utente (slider manuali, server dei dati, file di test).
// La policy ascolta solo questa interfaccia, quindi la sorgente si puo' cambiare a runtime.
public interface IUserStateProvider
{
    event Action<UserState> OnStateUpdated;
    UserState CurrentState { get; }
}
