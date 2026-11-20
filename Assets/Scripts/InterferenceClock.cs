using System;
using UnityEngine;

// Orologio e generatori casuali dei distrattori. A parità di seme, ogni distrattore
// ripete le stesse scelte negli stessi istanti (interferenza riproducibile in Test e Baseline).
public static class InterferenceClock
{
    public static bool IsReproducible { get; private set; }
    public static int Seed { get; private set; } = Environment.TickCount; // casuale finché non parte un test
    static float startTime;

    // Secondi dall'ultimo Restart, cioè dall'inizio del test (Time.time conta invece dal Play).
    public static float Time => UnityEngine.Time.time - startTime;

    // Avvisa i distrattori di ricreare il generatore e azzerare i timer.
    public static event Action OnRestart;

    // Azzera i campi statici a ogni Play (servono se il domain reload è disattivato).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsReproducible = false;
        Seed = Environment.TickCount;
        startTime = 0f;
        OnRestart = null;
    }

    // Inizio di un test: nuovo seme, orologio a zero, distrattori riavviati.
    public static void Restart(int seed, bool reproducible)
    {
        Seed = seed;
        IsReproducible = reproducible;
        startTime = UnityEngine.Time.time;
        OnRestart?.Invoke();
    }

    // Fine del test: i distrattori proseguono senza essere riavviati.
    public static void EndReproducible()
    {
        IsReproducible = false;
    }

    // Generatore di un distrattore ("channel" = suo nome). Stesso seme + stesso nome = stessa sequenza,
    // indipendente da quella degli altri distrattori.
    public static System.Random CreateRandom(string channel)
    {
        return new System.Random(unchecked(Seed * 31 + StableHash(channel)));
    }

    // Hash FNV-1a: stesso risultato su ogni piattaforma ed esecuzione (string.GetHashCode no).
    static int StableHash(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in text)
            {
                hash ^= c;
                hash *= 16777619;
            }
            return (int)hash;
        }
    }
}

// Metodi di UnityEngine.Random riproposti su System.Random.
public static class SystemRandomExtensions
{
    // Float in [min, max].
    public static float Range(this System.Random rng, float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    // Int in [min, max) (max escluso, come UnityEngine.Random.Range con gli int).
    public static int Range(this System.Random rng, int min, int max)
    {
        return max <= min ? min : rng.Next(min, max);
    }

    // Float in [0, 1].
    public static float Value(this System.Random rng)
    {
        return (float)rng.NextDouble();
    }
}
