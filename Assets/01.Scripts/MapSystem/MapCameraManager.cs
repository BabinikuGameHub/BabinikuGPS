using UnityEngine;
using UnityEngine.Events;
using MapSystem;

namespace MapSystem
{
    public class MapCameraManager : MonoBehaviour
    {
        public static MapCameraManager Instance;

        [SerializeField] private Camera _referenceCamera;
        [SerializeField] private float _minZoom = 2f;
        [SerializeField] private float _maxZoom = 20f;
        
        private float _zoom = 17f;
        public float Zoom
        {
            get => _zoom;
            set
            {
                _zoom = Mathf.Clamp(value, _minZoom, _maxZoom);
                UpdateCameraHeight();
                OnZoomChange.Invoke();
            }
        }

        public UnityEvent OnZoomChange;

        private void Awake()
        {
            Instance = this;
            if (OnZoomChange == null) OnZoomChange = new UnityEvent();
            if (_referenceCamera == null) _referenceCamera = Camera.main;
        }

        private void Start()
        {
            UpdateCameraHeight();
        }

        private void UpdateCameraHeight()
        {
            // Simple mapping from Zoom Level to Height
            // Level 17 is roughly street level (~100m?)
            // This is a rough approximation: Height = 10000 / 2^(Zoom - 10)
            // Adjust logic as needed for Cesium
            
            // For now, let's just pretend we tell the provider to handle it
            // IMapProvider.Instance.SetZoom(_zoom); 
        }

        public void SetCameraPosition(Vector3 position)
        {
            _referenceCamera.transform.position = new Vector3(position.x, _referenceCamera.transform.position.y, position.z);
        }

        public void ResetCameraPosition()
        {
            // Reset to player or default
            Zoom = 17f;
        }
    }
}
