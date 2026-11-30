using UnityEngine;

// Marker components added by LabLevelGenerator.

/// <summary>Cheese. The rat eats it with Q (see RatInvisibility) to turn invisible.</summary>
public class LevelPickup : MonoBehaviour
{
    public float invisibleSeconds = 30f;
}

public class LevelHazard : MonoBehaviour { }   // scientist
public class LevelGoal : MonoBehaviour { }     // win vent
