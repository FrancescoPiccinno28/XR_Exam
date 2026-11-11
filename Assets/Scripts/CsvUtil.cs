using System;
using System.Globalization;
using System.IO;
using UnityEngine;

// Piccole funzioni comuni a tutti i file CSV dei log: numeri sempre con il punto decimale
// (InvariantCulture, indipendente dalla lingua del sistema) e testo con escaping RFC 4180.
public static class CsvUtil
{
    public static string F(float value)
    {
        return value.ToString("F3", CultureInfo.InvariantCulture);
    }

    public static string I(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    public static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        bool needsQuoting = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        if (!needsQuoting) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static string Now()
    {
        return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }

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

    // Toglie dai nomi dei file i caratteri non ammessi (es. un ID partecipante con '/').
    public static string SafeFileName(string text)
    {
        if (string.IsNullOrEmpty(text)) return "X";
        foreach (char c in Path.GetInvalidFileNameChars()) text = text.Replace(c, '-');
        return text.Replace(' ', '_');
    }
}
