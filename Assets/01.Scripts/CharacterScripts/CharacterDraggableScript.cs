using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;

public class CharacterDraggableScript : MonoBehaviour
{
    private const float DragDistanceThresholdPixels = 18f;
    private const float TapDurationThresholdSeconds = 0.35f;

    [SerializeField] private Camera mainCamera;
    private UnityEngine.AI.NavMeshAgent navMeshAgent;
    private bool isDragging = false;
    private bool wasDragged = false;
    private float pointerDownTime;
    private Vector3 pointerDownScreenPos;
    private Vector3 offset;
    private Vector3 originalPosition;
    private CharacterRandomMover randomMover;
    private CafeFieldCharacter cafeCharacter;

    private Camera ActiveCam => GameManager.ActiveCamera != null ? GameManager.ActiveCamera : mainCamera;

    void Start()
    {
        mainCamera = Camera.main;
        navMeshAgent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        randomMover = GetComponent<CharacterRandomMover>();
        cafeCharacter = GetComponent<CafeFieldCharacter>();
    }

    void Update()
    {
        HandleInput();
    }

    private static bool IsPointerOverUi()
    {
        if (EventSystem.current == null)
            return false;

        if (EventSystem.current.IsPointerOverGameObject())
            return true;

        if (Input.touchCount > 0 && EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId))
            return true;

        return false;
    }

    void HandleInput()
    {
        Camera cam = ActiveCam;
        if (cam == null)
            return;

        if (Input.GetMouseButtonDown(0))
        {
            if (IsPointerOverUi())
                return;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastHit hit;

            if (Physics.Raycast(ray, out hit))
            {
                if (hit.collider.gameObject == gameObject)
                {
                    isDragging = true;
                    wasDragged = false;
                    pointerDownTime = Time.unscaledTime;
                    pointerDownScreenPos = Input.mousePosition;
                    originalPosition = transform.position;
                    offset = hit.point - transform.position;
                    if (navMeshAgent != null && navMeshAgent.isOnNavMesh)
                        navMeshAgent.ResetPath();
                    if (randomMover != null)
                        randomMover.Hold();
                }
            }
        }

        if (isDragging && Input.GetMouseButtonUp(0))
        {
            isDragging = false;

            float elapsed = Time.unscaledTime - pointerDownTime;
            float movePx = Vector2.Distance(Input.mousePosition, pointerDownScreenPos);
            bool isTap = !wasDragged && elapsed < TapDurationThresholdSeconds && movePx < DragDistanceThresholdPixels;

            if (isTap)
            {
                if (cafeCharacter == null)
                    cafeCharacter = GetComponent<CafeFieldCharacter>();
                if (cafeCharacter != null)
                    cafeCharacter.TriggerTapReaction();

                if (randomMover != null)
                    randomMover.Resume();
                return;
            }

            if (navMeshAgent != null)
            {
                NavMeshHit navHit;
                if (NavMesh.SamplePosition(transform.position, out navHit, 5.0f, NavMesh.AllAreas))
                {
                    navMeshAgent.Warp(navHit.position);
                }
                else
                {
                    navMeshAgent.Warp(originalPosition);
                }
            }

            if (randomMover != null)
                randomMover.Resume();
        }

        if (isDragging)
        {
            if (!wasDragged)
            {
                float elapsed = Time.unscaledTime - pointerDownTime;
                float movePx = Vector2.Distance(Input.mousePosition, pointerDownScreenPos);
                if (movePx >= DragDistanceThresholdPixels || elapsed >= TapDurationThresholdSeconds)
                    wasDragged = true;
            }

            if (!wasDragged)
                return;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            RaycastHit hit;

            if (Physics.Raycast(ray, out hit, Mathf.Infinity, LayerMask.GetMask("Ground")))
            {
                Vector3 targetPosition = hit.point;
                transform.position = targetPosition;
            }
        }
    }
}
