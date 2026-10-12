using UnityEngine;

// Si aggancia allo stesso GameObject del bersaglio (quello taggato "TargetFace" che
// ArrowController usa gia' per il punteggio). Unity chiama OnCollisionEnter su TUTTI
// gli script presenti sull'oggetto colpito, quindi questo script riceve lo stesso
// evento di collisione di ArrowController senza bisogno di modificarlo: durante la
// calibrazione registra il punto di impatto in AimCalibrationManager, altrimenti
// non fa nulla (il punteggio normale continua a funzionare come sempre).
public class TargetCalibrationListener : MonoBehaviour
{
    void OnCollisionEnter(Collision collision)
    {
        if (AimCalibrationManager.Instance == null) return;
        if (!AimCalibrationManager.Instance.IsCalibrating) return;

        ContactPoint contact = collision.GetContact(0);
        AimCalibrationManager.Instance.RegisterCalibrationHit(contact.point);
    }
}
