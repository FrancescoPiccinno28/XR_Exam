using UnityEngine;

// Si aggancia allo stesso GameObject del bersaglio (quello taggato "TargetFace" che
// ArrowController usa gia' per il punteggio).
//
// NOTA: la registrazione dei tiri di calibrazione NON passa piu' da qui. Questo script
// si basava sulla collisione fisica reale (OnCollisionEnter), che durante una forte
// disallineamento puo' non scattare mai (la freccia manca semplicemente il collider del
// bersaglio), bloccando la calibrazione proprio quando servirebbe di piu'. Ora e'
// ArrowController.Launch() che, al momento del lancio, chiama
// AimCalibrationManager.RegisterCalibrationShot(...) calcolando analiticamente (con la
// formula del moto parabolico) dove la freccia colpirebbe il piano del bersaglio - cosa
// che funziona sempre, indipendentemente dall'esito della collisione fisica. Questo
// script resta solo come posto per eventuale logica futura legata al bersaglio, ma non
// deve richiamare RegisterCalibrationHit per evitare di contare due volte lo stesso tiro.
public class TargetCalibrationListener : MonoBehaviour
{
}
