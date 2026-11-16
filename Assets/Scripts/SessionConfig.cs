using System;
using System.IO;
using UnityEngine;

// =====================================================================================
// SessionConfig  -  configurazione della sessione, letta da un file modificabile
// =====================================================================================
// File: Assets/StreamingAssets/SessionConfig.json (in una build: <NomeApp>_Data/StreamingAssets/).
// Di norma i valori si inseriscono all'avvio dell'app, nella schermata iniziale sul monitor
// (GameModeSelector, riquadro "Dati della sessione"): il file viene precompilato da li' e
// riscritto con i valori confermati. Si puo' anche modificare con un editor di testo. Esempio:
//
//   {
//     "participantId": "P01",
//     "sessionId": "",
//     "shotsPerSession": 10,
//     "notes": "prima prova"
//   }
//
//   participantId   codice del partecipante, nella forma P<numero> (es. P01; la schermata
//                   iniziale non fa partire la sessione con un formato diverso): ogni riga dei log, e la cartella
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

        config.Normalize();
        return config;
    }

    // Formato obbligatorio dell'ID partecipante: P seguito da un numero (P1, P01, P123).
    // Le minuscole sono accettate e convertite (p01 -> P01).
    public static bool IsValidParticipantId(string id)
    {
        return !string.IsNullOrEmpty(id) &&
               System.Text.RegularExpressions.Regex.IsMatch(id.Trim(), "^[Pp][0-9]+$");
    }

    // Valori puliti: ID senza spazi ai bordi, partecipante mai vuoto.
    public void Normalize()
    {
        participantId = (participantId ?? "").Trim();
        if (participantId.Length == 0) participantId = "P00";
        sessionId = (sessionId ?? "").Trim();
        notes = notes ?? "";
    }

    // Riscrive SessionConfig.json con questi valori (usato dalla schermata iniziale).
    public bool Save(out string error)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            error = null;
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
    }
}
