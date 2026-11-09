using System;
using System.Globalization;
using System.Text.RegularExpressions;

// =====================================================================================
// AttentionDataSample  -  CONTRATTO DEI DATI tra il fornitore esterno e l'app
// =====================================================================================
// E' la struttura del JSON che un software esterno (o il simulatore Node.js in
// ExternalAttentionClient/) invia all'app con una richiesta HTTP:
//
//     POST http://127.0.0.1:8765/attention
//     {
//       "schemaVersion": 1,            // obbligatorio: versione del contratto
//       "focus": 0.62,                 // obbligatorio, 0..1
//       "cognitiveLoad": 0.31,         // obbligatorio, 0..1
//       "confidence": 0.88,            // obbligatorio, 0..1
//       "sequence": 42,                // consigliato: contatore crescente dei campioni
//       "timestampMs": 1731150000000,  // consigliato: istante del campione (Unix, ms)
//       "sourceId": "simulatore-01",   // consigliato: chi invia
//       "windowSeconds": 2.0           // consigliato: su quanti secondi e' stata fatta la media
//     }
//
// I valori sono gia' "pronti da usare": la media sulla finestra (2 s) la calcola chi invia.
// La descrizione completa per il fornitore e' in ExternalAttentionClient/PROTOCOLLO.md.
//
// Questo file NON dipende da Unity (niente UnityEngine): cosi' le stesse regole di
// validazione si possono provare anche fuori da Unity.
// =====================================================================================
[Serializable]
public class AttentionDataSample
{
    public const int SupportedSchemaVersion = 1;

    public int schemaVersion;
    public string sourceId;
    public long sequence;
    public long timestampMs;
    public float windowSeconds;
    public float focus;
    public float cognitiveLoad;
    public float confidence;

    static readonly string[] RequiredFields = { "schemaVersion", "focus", "cognitiveLoad", "confidence" };

    // Controlla che un campione rispetti il contratto. "rawJson" e' il testo ricevuto (serve
    // per verificare che i campi obbligatori ci siano davvero: un deserializzatore JSON mette 0
    // ai campi mancanti, e 0 sarebbe un valore valido); "parsed" e' lo stesso JSON gia'
    // convertito in oggetto. Se qualcosa non va, "error" spiega cosa, in modo leggibile per
    // chi ha inviato il dato.
    public static bool TryValidate(string rawJson, AttentionDataSample parsed, out string error)
    {
        if (parsed == null)
        {
            error = "JSON non valido o vuoto";
            return false;
        }

        foreach (string field in RequiredFields)
        {
            if (!Regex.IsMatch(rawJson, "\"" + field + "\"\\s*:"))
            {
                error = "campo obbligatorio mancante: " + field;
                return false;
            }
        }

        if (parsed.schemaVersion != SupportedSchemaVersion)
        {
            error = "schemaVersion non supportata: " + parsed.schemaVersion + " (attesa " + SupportedSchemaVersion + ")";
            return false;
        }

        if (!IsInUnitRange(parsed.focus, "focus", out error)) return false;
        if (!IsInUnitRange(parsed.cognitiveLoad, "cognitiveLoad", out error)) return false;
        if (!IsInUnitRange(parsed.confidence, "confidence", out error)) return false;

        error = null;
        return true;
    }

    static bool IsInUnitRange(float value, string name, out string error)
    {
        if (float.IsNaN(value) || value < 0f || value > 1f)
        {
            error = name + " fuori dall'intervallo [0, 1]: " + value.ToString(CultureInfo.InvariantCulture);
            return false;
        }
        error = null;
        return true;
    }
}
