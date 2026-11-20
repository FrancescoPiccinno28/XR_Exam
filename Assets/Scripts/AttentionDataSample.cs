using System;
using System.Globalization;
using System.Text.RegularExpressions;

// Contratto dei dati tra il client esterno e l'app: un campione JSON inviato con
// POST http://127.0.0.1:8765/attention, gia' mediato sulla finestra (2 s) da chi invia.
// Descrizione completa in ExternalAttentionClient/PROTOCOLLO.md. Non dipende da Unity.
[Serializable]
public class AttentionDataSample
{
    public const int SupportedSchemaVersion = 1;

    // Obbligatori: schemaVersion, focus, cognitiveLoad, confidence (0..1).
    // Consigliati: sourceId, sequence (contatore), timestampMs (Unix, ms), windowSeconds.
    public int schemaVersion;
    public string sourceId;
    public long sequence;
    public long timestampMs;
    public float windowSeconds;
    public float focus;
    public float cognitiveLoad;
    public float confidence;

    static readonly string[] RequiredFields = { "schemaVersion", "focus", "cognitiveLoad", "confidence" };

    // Verifica il campione. rawJson serve a controllare che i campi obbligatori ci siano davvero
    // (il parser mette 0 a quelli mancanti). In caso di errore, error spiega il problema al client.
    public static bool TryValidate(string rawJson, AttentionDataSample parsed, out string error)
    {
        // JSON non leggibile
        if (parsed == null)
        {
            error = "JSON non valido o vuoto";
            return false;
        }

        // Campi obbligatori presenti nel testo
        foreach (string field in RequiredFields)
        {
            if (!Regex.IsMatch(rawJson, "\"" + field + "\"\\s*:"))
            {
                error = "campo obbligatorio mancante: " + field;
                return false;
            }
        }

        // Versione del contratto
        if (parsed.schemaVersion != SupportedSchemaVersion)
        {
            error = "schemaVersion non supportata: " + parsed.schemaVersion + " (attesa " + SupportedSchemaVersion + ")";
            return false;
        }

        // Valori nell'intervallo 0..1
        if (!IsInUnitRange(parsed.focus, "focus", out error)) return false;
        if (!IsInUnitRange(parsed.cognitiveLoad, "cognitiveLoad", out error)) return false;
        if (!IsInUnitRange(parsed.confidence, "confidence", out error)) return false;

        error = null;
        return true;
    }

    // true se value e' in [0, 1]; altrimenti error descrive il problema.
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
