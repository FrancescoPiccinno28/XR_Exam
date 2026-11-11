using System;
using UnityEngine;

// =====================================================================================
// InterferenceClock  -  orologio e numeri casuali CONDIVISI dai distrattori
// =====================================================================================
// Perche' esiste: per rendere l'interferenza RIPRODUCIBILE (modalita' Test) ogni distrattore
// deve, a ogni sessione di test, rifare esattamente le stesse scelte "casuali" negli stessi
// istanti. Per questo i distrattori non usano piu' UnityEngine.Random (un unico generatore
// condiviso da tutto il gioco, il cui ordine di chiamata cambia da un'esecuzione all'altra) ma:
//
//   - un generatore PROPRIO per ciascun distrattore (CreateRandom("Audio"), ...), ricavato dal
//     seme della sessione + il nome del distrattore: le sequenze dei vari distrattori non si
//     disturbano tra loro;
//   - un orologio di sessione (InterferenceClock.Time) che riparte da 0 all'inizio del test,
//     al posto di Time.time (che dipende da quando e' stato premuto Play).
//
// Restart(seed, reproducible) azzera l'orologio e avvisa tutti i distrattori (OnRestart), che
// ricreano il loro generatore e rimettono a zero timer e fasi.
// Fuori dalla modalita' Test il seme e' casuale: i distrattori si comportano come prima.
// =====================================================================================
public static class InterferenceClock
{
    public static bool IsReproducible { get; private set; }
    public static int Seed { get; private set; } = Environment.TickCount;

    static float startTime;

    // Secondi trascorsi dall'ultimo Restart (inizio del test).
    public static float Time => UnityEngine.Time.time - startTime;

    public static event Action OnRestart;

    // Con "Enter Play Mode Options" (domain reload disattivato) le variabili statiche
    // sopravvivono tra un Play e l'altro: le azzeriamo a mano.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsReproducible = false;
        Seed = Environment.TickCount;
        startTime = 0f;
        OnRestart = null;
    }

    public static void Restart(int seed, bool reproducible)
    {
        Seed = seed;
        IsReproducible = reproducible;
        startTime = UnityEngine.Time.time;
        OnRestart?.Invoke();
    }

    // Esce dalla modalita' riproducibile senza toccare lo stato dei distrattori.
    public static void EndReproducible()
    {
        IsReproducible = false;
    }

    // Generatore di un singolo distrattore. Stesso seme + stesso nome = stessa sequenza.
    public static System.Random CreateRandom(string channel)
    {
        return new System.Random(unchecked(Seed * 31 + StableHash(channel)));
    }

    // Hash FNV-1a: identico su ogni piattaforma ed esecuzione (string.GetHashCode non lo e').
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

// Stessi comodi metodi di UnityEngine.Random, ma su un System.Random.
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
