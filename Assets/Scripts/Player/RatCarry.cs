using UnityEngine;
using System.Collections.Generic;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public class RatCarry : MonoBehaviour
{
    private InputAction _interactAction;
    [SerializeField]
    private bool interact = false;
    [SerializeField]
    private bool interactHeld = false;

    [SerializeField]
    private CarryableObject carriedObject;

    private CarryableObject conflObject;
    private LabLevelGenerator roomGenerator;

    [SerializeField]
    private List<CarryableObject> objectsInRange;
    [SerializeField]
    private CarryableObject closestObjInRange;

    public void AddObjectInRange(CarryableObject objInRange) {
        if (!objectsInRange.Contains(objInRange)) {
            objectsInRange.Add(objInRange);
        }
    }

    public void RemoveObjectFromRange(CarryableObject objInRange) {
        objInRange.gameObject.layer = 0; // Default
        objectsInRange.Remove(objInRange);
    }

    private void Awake() {
       _interactAction = InputSystem.actions.FindAction("Interact");
       roomGenerator = FindFirstObjectByType<LabLevelGenerator>();
    }

    private void FixedUpdate() {
        // Interact Press
        if (_interactAction.ReadValue<float>() > 0) {
            interact = !interactHeld;
            interactHeld = true;
        }
        else {
            interact = false;
            interactHeld = false;
        }

        if (carriedObject) {
            ManageCarry();
        }
        else {
            ManagePickup();
        }
    }

    private void ManageCarry() {
        if (interact) {
            Drop();
        }
        else {
            carriedObject.transform.position = transform.position + new Vector3(0f, carriedObject.carryHeight, 0f);
        }
    }

    private void ManagePickup() {
        if (objectsInRange.Count > 0) {
            // Find closest object to pickup
            float minSqrDistance = 10000000;
            foreach (CarryableObject obj in objectsInRange) {
                obj.gameObject.layer = 0; // Default
                Vector3 offsetVector = obj.transform.position - transform.position;
                float sqrDistance = offsetVector.sqrMagnitude;

                if (sqrDistance < minSqrDistance) {
                    closestObjInRange = obj;
                    minSqrDistance = sqrDistance;
                }
            }

            closestObjInRange.gameObject.layer = 13; // Outline

            // Pickup Object
            if (interact) {
                interact = false;
                Pickup(closestObjInRange);
            }
        }
        else {
            closestObjInRange = null;
        }
    }

    private void Pickup(CarryableObject obj) {
        carriedObject = obj;
        objectsInRange.Remove(obj);
        var navObstacle = obj.GetComponent<NavMeshObstacle>();
        if (navObstacle) navObstacle.enabled = false;
        foreach (Collider collider in obj.GetComponents<Collider>()) {
            collider.enabled = false;
        }
        Rigidbody objRb = obj.GetComponent<Rigidbody>();
        if (objRb) {
            objRb.isKinematic = true;
            objRb.detectCollisions = false;
        }
        ManageCarry();
    }

    private void Drop() {
        foreach (Collider collider in carriedObject.GetComponents<Collider>()) {
            collider.enabled = true;
        }
        Rigidbody objRb = carriedObject.GetComponent<Rigidbody>();
        if (objRb) {
            objRb.isKinematic = false;
            objRb.detectCollisions = true;
        }

        var pos = Camera.main.cameraToWorldMatrix;
        Vector3 check = pos.MultiplyPoint3x4(new Vector3(0,0,-0.5F));
        if(check.y < 0){}                               //catches when object is placed out of bounds
        else if(roomGenerator != null && !roomGenerator.IsInsideLab(check)){}   //outside the rooms or inside a wall
        else if (objectsInRange.Count != 0) {           //if object is being put into another
            conflObject = objectsInRange[objectsInRange.Count - 1];
            float heightofObject = conflObject.GetComponent<Collider>().bounds.max.y;
            carriedObject.transform.position = new Vector3(check.x, heightofObject + 0.02F, check.z);
        }
        else{   
            carriedObject.transform.position = check;
        }
        var navObstacle = carriedObject.GetComponent<NavMeshObstacle>();
        if (navObstacle) navObstacle.enabled = true;
        carriedObject = null;
    }
}
