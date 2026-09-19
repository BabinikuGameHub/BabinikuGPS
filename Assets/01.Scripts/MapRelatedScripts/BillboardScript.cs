using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BillboardScript : MonoBehaviour
{
    void LateUpdate()
    {
        Camera activeCamera = GameManager.ActiveCamera;
        if (activeCamera == null) return;

        transform.rotation = activeCamera.transform.rotation;
    }
}
