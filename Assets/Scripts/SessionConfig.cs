using System;
using System.IO;
using UnityEngine;

// =====================================================================================
// SessionConfig  -  configurazione della sessione, letta da un file modificabile
// =====================================================================================
// File: Assets/StreamingAssets/SessionConfig.json (in una build: <NomeApp>_Data/StreamingAssets/).
// Si modifica con un qualsiasi editor di testo, SENZA ricompilare. Esempio:
//
//   {
//     "participantId": "P01",
//     "sessionId": "",
//     "shotsPerSession": 10,
//     "notes": "prima prova"
//   }
//
//   participantId   codice del partecipante: ogni riga dei log, e la cartella
//                   Logs/Sessions/<participantId>/ che raccoglie tutte le sue sessioni
//   sessionId       codice della sessione; vuoto = numerazione automatica (Session1, Session2, ...
//                   per quel partecipante). Se indicato, la cartella si chiama Session_<sessionId>
//   shotsPerSession numero di tiri della sessione; 0 o negativo = nessun limite (la sessione si
//                   chiude quando si chiude l'app)
//   notes           testo libero, copiato nel file _SessionInfo.json della sessione
//
// Se il file manca viene creato con i valori predefiniti. Documentazione completa:
// Documentazione/Formato_Log_e_Configurazione.md
// =====================================================================================
[Serializable]
public class SessionConfig
{
    public string participantId = "P00";
    public string sessionId = "";
    public int shotsPerSession = -1;
    public string notes = "";

    public const string FileName = "SessionConfig.json";

    public static string FilePath => Path.Combine(Application.streamingAssetsPath, FileName);

    public bool HasShotLimit => shotsPerSession > 0;

    public static SessionConfig Load()
    {
        string path = FilePath;
        SessionConfig config = new SessionConfig();

        if (!File.Exists(path))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonUtility.ToJson(config, true));
                Debug.Log($"[SessionConfig] File non trovato: creato con i valori predefiniti in {path}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SessionConfig] File non trovato e impossibile crearlo ({e.Message}): uso i valori predefiniti.");
            }
            return config;
        }

        try
        {
            JsonUtility.FromJsonOverwrite(File.ReadAllText(path), config);
        }
        catch (Exception e)
        {
            Debug.LogError($"[SessionConfig] {path} non e' un JSON valido ({e.Message}): uso i valori predefiniti.");
            config = new SessionConfig();
        }

        if (string.IsNullOrWhiteSpace(config.participantId)) config.participantId = "P00";
        config.participantId = config.participantId.Trim();
        config.sessionId = (config.sessionId ?? "").Trim();
        config.notes = config.notes ?? "";
        return config;
    }
}
