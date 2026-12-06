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
    private GameObject dropPreview;
    private Material dropPreviewMaterial;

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
       CreateDropPreview();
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
            if (dropPreview) dropPreview.SetActive(false);
            ManagePickup();
        }
    }

    private void ManageCarry() {
        if (interact) {
            Drop();
        }
        else {
            carriedObject.transform.position = transform.position + new Vector3(0f, carriedObject.carryHeight, 0f);
            UpdateDropPreview();
        }
    }

    private void CreateDropPreview() {
        dropPreview = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dropPreview.name = "DropPreview";
        dropPreview.transform.localScale = Vector3.one * 0.1f;
        var collider = dropPreview.GetComponent<Collider>();
        if (collider) collider.enabled = false;

        var renderer = dropPreview.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader != null) {
            dropPreviewMaterial = new Material(shader);
            Color color = GameUI.CarryDropColor;
            color.a = 0.8f;
            if (dropPreviewMaterial.HasProperty("_BaseColor")) dropPreviewMaterial.SetColor("_BaseColor", color);
            if (dropPreviewMaterial.HasProperty("_Color")) dropPreviewMaterial.SetColor("_Color", color);
            if (dropPreviewMaterial.HasProperty("_Surface")) dropPreviewMaterial.SetFloat("_Surface", 1f);
            if (dropPreviewMaterial.HasProperty("_Blend")) dropPreviewMaterial.SetFloat("_Blend", 0f); // Alpha blend
            if (dropPreviewMaterial.HasProperty("_SrcBlend")) dropPreviewMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (dropPreviewMaterial.HasProperty("_DstBlend")) dropPreviewMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (dropPreviewMaterial.HasProperty("_SrcBlendAlpha")) dropPreviewMaterial.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (dropPreviewMaterial.HasProperty("_DstBlendAlpha")) dropPreviewMaterial.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (dropPreviewMaterial.HasProperty("_ZWrite")) dropPreviewMaterial.SetFloat("_ZWrite", 0f);
            dropPreviewMaterial.SetOverrideTag("RenderType", "Transparent");
            dropPreviewMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            dropPreviewMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            renderer.sharedMaterial = dropPreviewMaterial;
        }
        dropPreview.SetActive(false);
    }

    private void UpdateDropPreview() {
        if (!dropPreview || !carriedObject) return;
        dropPreview.transform.position = GetDropPosition();
        dropPreview.SetActive(true);
    }

    private Vector3 GetDropPosition() {
        Vector3 fallback = carriedObject.transform.position;
        if (Camera.main == null) return fallback;

        Matrix4x4 cameraMatrix = Camera.main.cameraToWorldMatrix;
        Vector3 check = cameraMatrix.MultiplyPoint3x4(new Vector3(0f, 0f, -0.5f));
        if (check.y < 0f || (roomGenerator != null && !roomGenerator.IsInsideLab(check))) return fallback;

        if (objectsInRange != null && objectsInRange.Count > 0) {
            conflObject = objectsInRange[objectsInRange.Count - 1];
            Collider otherCollider = conflObject != null ? conflObject.GetComponent<Collider>() : null;
            if (otherCollider != null)
                return new Vector3(check.x, otherCollider.bounds.max.y + 0.02f, check.z);
        }
        return check;
    }

    private void OnDestroy() {
        if (dropPreview) Destroy(dropPreview);
        if (dropPreviewMaterial) Destroy(dropPreviewMaterial);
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
        Vector3 dropPosition = GetDropPosition();
        foreach (Collider collider in carriedObject.GetComponents<Collider>()) {
            collider.enabled = true;
        }
        Rigidbody objRb = carriedObject.GetComponent<Rigidbody>();
        if (objRb) {
            objRb.isKinematic = false;
            objRb.detectCollisions = true;
        }

        carriedObject.transform.position = dropPosition;
        var navObstacle = carriedObject.GetComponent<NavMeshObstacle>();
        if (navObstacle) navObstacle.enabled = true;
        carriedObject = null;
        if (dropPreview) dropPreview.SetActive(false);
    }
}
