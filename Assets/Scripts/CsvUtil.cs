using System;
using System.Globalization;
using System.IO;
using UnityEngine;

// Funzioni comuni ai file CSV dei log: numeri con il punto decimale e testo con escaping RFC 4180.
public static class CsvUtil
{
    // Float con 3 decimali.
    public static string F(float value)
    {
        return value.ToString("F3", CultureInfo.InvariantCulture);
    }

    public static string I(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // Mette tra virgolette i testi con virgole, virgolette o a capo.
    public static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        bool needsQuoting = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        if (!needsQuoting) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    // Data e ora locali con i millisecondi.
    public static string Now()
    {
        return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }

    // Crea (o sovrascrive) il file con la riga di intestazione.
    public static void WriteHeader(string path, string header)
    {
        try
        {
            File.WriteAllText(path, header + "\n");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Log] Impossibile creare {path}: {e.Message}");
        }
    }

    // Aggiunge una riga in coda al file.
    public static void AppendRow(string path, params string[] fields)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            File.AppendAllText(path, string.Join(",", fields) + "\n");
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Log] Impossibile scrivere su {path}: {e.Message}");
        }
    }

    // Sostituisce i caratteri non ammessi nei nomi di file (es. '/' in un ID).
    public static string SafeFileName(string text)
    {
        if (string.IsNullOrEmpty(text)) return "X";
        foreach (char c in Path.GetInvalidFileNameChars()) text = text.Replace(c, '-');
        return text.Replace(' ', '_');
    }
}
