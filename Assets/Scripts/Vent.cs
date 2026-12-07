using UnityEngine;

public class Vent : MonoBehaviour
{
    [Tooltip("Show air blowing out of the vent.")]
    public bool airParticles = true;

    void Start() {
        if (airParticles && GetComponent<VentAirParticles>() == null) gameObject.AddComponent<VentAirParticles>();
    }

    public void OnTriggerEnter(Collider other) {
        if (other.gameObject.tag == "Player") {
            Rat rat = other.GetComponent<Rat>();
            rat.Win();
        }
    }
}
