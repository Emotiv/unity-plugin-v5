using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Vuplex.WebView;

/// <summary>
/// Provides a touch-only fallback for testing the XR scene on a normal phone.
/// Attach this component to XR Origin (XR Rig).
/// </summary>
public class MobileTouchXRController : MonoBehaviour
{
    [Header("Scene references")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Transform leftController;
    [SerializeField] private Transform rightController;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField] private float lookSpeed = 90f;
    [SerializeField] private float handMoveRange = 0.25f;
    [SerializeField] private float handAimRange = 30f;
    [SerializeField] private float clickDistance = 10f;

    private CharacterController characterController;
    private MobileTouchPad movePad;
    private MobileTouchPad leftHandPad;
    private MobileTouchPad lookPad;
    private Vector3 leftControllerStartPosition;
    private Vector3 rightControllerStartPosition;
    private Quaternion leftControllerStartRotation;
    private Quaternion rightControllerStartRotation;
    private float cameraPitch;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        cameraTransform = cameraTransform != null
            ? cameraTransform
            : transform.Find("Camera Offset/Main Camera");
        leftController = leftController != null
            ? leftController
            : FindChildByName("Left Controller");
        rightController = rightController != null
            ? rightController
            : FindChildByName("Right Controller");

        if (leftController != null)
        {
            leftControllerStartPosition = leftController.localPosition;
            leftControllerStartRotation = leftController.localRotation;
        }

        if (rightController != null)
        {
            rightControllerStartPosition = rightController.localPosition;
            rightControllerStartRotation = rightController.localRotation;
        }

        // Phone has no real XR pose device; TrackedPoseDriver would otherwise overwrite our touch-driven position every frame.
        DisableTrackedPoseDriver(leftController);
        DisableTrackedPoseDriver(rightController);

        Debug.Log($"MobileTouchXRController: camera={GetObjectName(cameraTransform)}, leftController={GetObjectName(leftController)}, rightController={GetObjectName(rightController)}", this);
    }

    private void Start()
    {
        CreateTouchInterface();
    }

    private void Update()
    {
        MoveRig();
        RotateCameraAndRightHand();
    }

    private void LateUpdate()
    {
        MoveLeftController();
    }

    private void MoveRig()
    {
        if (movePad == null || cameraTransform == null)
        {
            return;
        }

        Vector2 input = movePad.Value;
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        Vector3 movement = (forward * input.y + right * input.x) * moveSpeed;

        if (characterController != null && characterController.enabled)
        {
            characterController.Move(movement * Time.deltaTime);
        }
        else
        {
            transform.position += movement * Time.deltaTime;
        }
    }

    private void RotateCameraAndRightHand()
    {
        if (lookPad == null)
        {
            return;
        }

        Vector2 input = lookPad.Value;
        transform.Rotate(Vector3.up, input.x * lookSpeed * Time.deltaTime);
        cameraPitch = Mathf.Clamp(cameraPitch - input.y * lookSpeed * Time.deltaTime, -80f, 80f);

        if (cameraTransform != null)
        {
            cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        }

        if (rightController != null)
        {
            rightController.localPosition = rightControllerStartPosition +
                new Vector3(input.x, input.y, 0f) * handMoveRange;
            rightController.localRotation = rightControllerStartRotation *
                Quaternion.Euler(-input.y * handAimRange, input.x * handAimRange, 0f);
        }
    }

    private void MoveLeftController()
    {
        if (leftHandPad == null || leftController == null)
        {
            return;
        }

        Vector2 input = leftHandPad.Value;
        leftController.localPosition = leftControllerStartPosition +
            new Vector3(input.x, input.y, 0f) * handMoveRange;
        leftController.localRotation = leftControllerStartRotation *
            Quaternion.Euler(-input.y * handAimRange, input.x * handAimRange, 0f);
    }

    private Transform FindChildByName(string childName)
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name == childName)
            {
                return child;
            }
        }

        return null;
    }

    private string GetObjectName(Object target)
    {
        return target != null ? target.name : "MISSING";
    }

    private void DisableTrackedPoseDriver(Transform target)
    {
        if (target == null)
        {
            return;
        }

        foreach (Behaviour behaviour in target.GetComponents<Behaviour>())
        {
            if (behaviour.GetType().Name.Contains("TrackedPoseDriver"))
            {
                behaviour.enabled = false;
            }
        }
    }

    private enum ScreenAnchor
    {
        TopLeft,
        BottomLeft,
        MiddleLeft,
        TopRight,
        BottomRight,
        MiddleRight
    }

    private void CreateTouchInterface()
    {
        GameObject canvasObject = new GameObject("Mobile Touch Controls");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
        canvasObject.AddComponent<CanvasScaler>();
        canvasObject.AddComponent<GraphicRaycaster>();

        // Spread controls across separate screen regions so touch zones never overlap.
        movePad = CreatePad(canvas.transform, "MOVE", ScreenAnchor.BottomLeft, new Vector2(160f, 160f));
        leftHandPad = CreatePad(canvas.transform, "LEFT HAND", ScreenAnchor.TopLeft, new Vector2(160f, 160f));
        leftHandPad.HoldOnRelease = true;
        lookPad = CreatePad(canvas.transform, "LOOK", ScreenAnchor.BottomRight, new Vector2(160f, 160f));
        CreateClickButton(canvas.transform, "CLICK L", ScreenAnchor.MiddleLeft, new Vector2(170f, 0f), leftController);
        CreateClickButton(canvas.transform, "CLICK R", ScreenAnchor.MiddleRight, new Vector2(170f, 0f), rightController);
    }

    private MobileTouchPad CreatePad(Transform parent, string label, ScreenAnchor anchor, Vector2 offset)
    {
        GameObject padObject = CreatePanel(parent, label, anchor, offset, new Vector2(130f, 130f), new Color(0.05f, 0.08f, 0.12f, 0.65f));
        MobileTouchPad pad = padObject.AddComponent<MobileTouchPad>();
        pad.SetLabel(label);
        pad.SetHandleColor(new Color(0.2f, 0.55f, 1f, 0.9f));
        return pad;
    }

    private void CreateClickButton(Transform parent, string label, ScreenAnchor anchor, Vector2 offset, Transform controller)
    {
        GameObject buttonObject = CreatePanel(parent, label, anchor, offset, new Vector2(110f, 55f), new Color(0.1f, 0.35f, 0.75f, 0.9f));
        MobileTouchButton button = buttonObject.AddComponent<MobileTouchButton>();
        button.Initialize(() => ClickFromController(controller));
        AddText(buttonObject.transform, label, 18);
    }

    private GameObject CreatePanel(Transform parent, string name, ScreenAnchor anchor, Vector2 offset, Vector2 size, Color color)
    {
        GameObject panel = new GameObject(name);
        panel.transform.SetParent(parent, false);
        RectTransform rect = panel.AddComponent<RectTransform>();
        (Vector2 anchorPoint, Vector2 anchoredPosition) = GetAnchorLayout(anchor, offset);
        rect.anchorMin = anchorPoint;
        rect.anchorMax = anchorPoint;
        rect.pivot = anchorPoint;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = size;
        panel.AddComponent<Image>().color = color;
        return panel;
    }

    private (Vector2 anchorPoint, Vector2 anchoredPosition) GetAnchorLayout(ScreenAnchor anchor, Vector2 offset)
    {
        switch (anchor)
        {
            case ScreenAnchor.TopLeft:
                return (new Vector2(0f, 1f), new Vector2(offset.x, -offset.y));
            case ScreenAnchor.BottomLeft:
                return (new Vector2(0f, 0f), new Vector2(offset.x, offset.y));
            case ScreenAnchor.MiddleLeft:
                return (new Vector2(0f, 0.5f), new Vector2(offset.x, offset.y));
            case ScreenAnchor.TopRight:
                return (new Vector2(1f, 1f), new Vector2(-offset.x, -offset.y));
            case ScreenAnchor.BottomRight:
                return (new Vector2(1f, 0f), new Vector2(-offset.x, offset.y));
            case ScreenAnchor.MiddleRight:
                return (new Vector2(1f, 0.5f), new Vector2(-offset.x, offset.y));
            default:
                return (new Vector2(0f, 0f), offset);
        }
    }

    private void AddText(Transform parent, string value, int fontSize)
    {
        GameObject textObject = new GameObject("Label");
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Text text = textObject.AddComponent<Text>();
        text.text = value;
        text.alignment = TextAnchor.MiddleCenter;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.raycastTarget = false;
    }

    private void ClickFromController(Transform controller)
    {
        if (controller == null)
        {
            Debug.LogWarning("ClickFromController: controller is null, no click performed.");
            return;
        }

        Ray ray = new Ray(controller.position, controller.forward);
        Debug.Log($"ClickFromController: controller={controller.name}, pos={controller.position}, localPos={controller.localPosition}, rot={controller.rotation.eulerAngles}, direction={ray.direction}");

        if (ClickWebView(ray))
        {
            return;
        }

        if (ClickWorldSpaceUI(ray))
        {
            return;
        }

        if (!Physics.Raycast(ray, out RaycastHit hit, clickDistance))
        {
            Debug.Log("ClickFromController: no world-space UI and no physics hit within clickDistance.");
            return;
        }

        Debug.Log($"ClickFromController: physics hit '{hit.collider.gameObject.name}'");
        ExecuteEvents.ExecuteHierarchy(hit.collider.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        hit.collider.gameObject.SendMessage("OnPointerClick", new PointerEventData(EventSystem.current), SendMessageOptions.DontRequireReceiver);
    }

    private bool ClickWebView(Ray ray)
    {
        foreach (CanvasWebViewPrefab webViewPrefab in FindObjectsOfType<CanvasWebViewPrefab>())
        {
            if (webViewPrefab.WebView == null || !webViewPrefab.isActiveAndEnabled)
            {
                continue;
            }

            RectTransform rectTransform = webViewPrefab.transform as RectTransform;
            if (rectTransform == null)
            {
                continue;
            }

            Plane webViewPlane = new Plane(rectTransform.forward, rectTransform.position);
            if (!webViewPlane.Raycast(ray, out float distance) || distance < 0f)
            {
                continue;
            }

            Vector3 hitPoint = ray.GetPoint(distance);
            Vector3 localPoint = rectTransform.InverseTransformPoint(hitPoint);
            Rect rect = rectTransform.rect;
            if (!rect.Contains(new Vector2(localPoint.x, localPoint.y)))
            {
                continue;
            }

            float normalizedX = Mathf.InverseLerp(rect.xMin, rect.xMax, localPoint.x);
            float normalizedY = 1f - Mathf.InverseLerp(rect.yMin, rect.yMax, localPoint.y);
            Vector2 normalizedPoint = new Vector2(normalizedX, normalizedY);
            Debug.Log($"ClickWebView: prefab={webViewPrefab.name}, normalizedPoint={normalizedPoint}, distance={distance}");
            webViewPrefab.WebView.Click(normalizedPoint);
            Debug.Log($"ClickWebView: IWebView.Click dispatched to {webViewPrefab.name}");
            return true;
        }

        Debug.Log("ClickWebView: no initialized CanvasWebViewPrefab was hit by the controller ray.");
        return false;
    }

    private bool ClickWorldSpaceUI(Ray ray)
    {
        if (EventSystem.current == null || cameraTransform == null)
        {
            return false;
        }

        Camera cam = cameraTransform.GetComponent<Camera>();
        if (cam == null)
        {
            return false;
        }

        // World-space canvases here use TrackedDeviceGraphicRaycaster, which ignores screen-space
        // PointerEventData, so hit-test Selectables directly instead of going through the raycaster.
        Canvas[] allCanvases = FindObjectsOfType<Canvas>();
        int worldSpaceCount = 0;
        bool anyCanvasHit = false;
        foreach (Canvas canvas in allCanvases)
        {
            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                continue;
            }

            worldSpaceCount++;
            Vector3 planeNormal = canvas.transform.forward;
            Plane canvasPlane = new Plane(planeNormal, canvas.transform.position);
            bool hasDistance = canvasPlane.Raycast(ray, out float distance);

            if (!hasDistance || distance < 0f)
            {
                // Canvas may face the opposite way from what transform.forward suggests; retry with the flipped normal.
                Plane flippedPlane = new Plane(-planeNormal, canvas.transform.position);
                hasDistance = flippedPlane.Raycast(ray, out distance);
            }

            if (!hasDistance || distance < 0f)
            {
                Debug.Log($"ClickWorldSpaceUI: canvas '{canvas.name}' at {canvas.transform.position} not hit (ray origin={ray.origin}, dir={ray.direction}).");
                continue;
            }

            anyCanvasHit = true;
            Vector3 hitPoint = ray.GetPoint(distance);
            Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(cam, hitPoint);
            Debug.Log($"ClickWorldSpaceUI: ray hit canvas '{canvas.name}' plane at screenPoint={screenPoint}, distance={distance}");

            foreach (Selectable selectable in canvas.GetComponentsInChildren<Selectable>())
            {
                if (!selectable.interactable || !(selectable.transform is RectTransform rect))
                {
                    continue;
                }

                if (!RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, cam))
                {
                    continue;
                }

                Debug.Log($"ClickWorldSpaceUI: screenPoint is inside selectable '{selectable.gameObject.name}' ({selectable.GetType().Name})");

                if (selectable is TMP_InputField tmpInputField)
                {
                    EventSystem.current.SetSelectedGameObject(tmpInputField.gameObject);
                    tmpInputField.ActivateInputField();
                    Debug.Log($"ClickWorldSpaceUI: activated TMP_InputField '{tmpInputField.gameObject.name}'");
                    return true;
                }

                if (selectable is InputField inputField)
                {
                    EventSystem.current.SetSelectedGameObject(inputField.gameObject);
                    inputField.ActivateInputField();
                    Debug.Log($"ClickWorldSpaceUI: activated InputField '{inputField.gameObject.name}'");
                    return true;
                }

                if (selectable is Button button)
                {
                    button.onClick.Invoke();
                    Debug.Log($"ClickWorldSpaceUI: invoked Button.onClick on '{button.gameObject.name}'");
                    return true;
                }

                ExecuteEvents.ExecuteHierarchy(selectable.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
                Debug.Log($"ClickWorldSpaceUI: dispatched pointerClickHandler to '{selectable.gameObject.name}'");
                return true;
            }

            Debug.Log($"ClickWorldSpaceUI: canvas '{canvas.name}' hit, but no interactable Selectable at screenPoint={screenPoint}");
        }

        if (!anyCanvasHit)
        {
            Debug.Log($"ClickWorldSpaceUI: ray did not hit any world-space canvas plane. worldSpaceCanvasCount={worldSpaceCount}, totalCanvases={allCanvases.Length}");
        }

        return false;
    }

    private void OnDestroy()
    {
        GameObject touchCanvas = GameObject.Find("Mobile Touch Controls");
        if (touchCanvas != null)
        {
            Destroy(touchCanvas);
        }
    }
}

public class MobileTouchPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
{
    public Vector2 Value { get; private set; }

    /// When true, the last dragged value/handle position is kept after release instead of snapping back to center.
    public bool HoldOnRelease;

    private RectTransform padRect;
    private Image handle;
    private Vector2 handleStartPosition;
    private float radius;
    private int touchId = -1;

    private void Awake()
    {
        padRect = GetComponent<RectTransform>();
        radius = Mathf.Min(padRect.rect.width, padRect.rect.height) * 0.38f;
        GameObject handleObject = new GameObject("Handle");
        handleObject.transform.SetParent(transform, false);
        RectTransform handleRect = handleObject.AddComponent<RectTransform>();
        handleRect.sizeDelta = new Vector2(54f, 54f);
        handleRect.anchoredPosition = Vector2.zero;
        handle = handleObject.AddComponent<Image>();
        handle.raycastTarget = false;
        handleStartPosition = Vector2.zero;
    }

    private void Update()
    {
        bool activeTouchFound = false;
        for (int index = 0; index < Input.touchCount; index++)
        {
            Touch touch = Input.GetTouch(index);
            if (touchId != -1 && touch.fingerId != touchId)
            {
                continue;
            }

            if (touchId == -1 && !RectTransformUtility.RectangleContainsScreenPoint(padRect, touch.position, null))
            {
                continue;
            }

            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                touchId = -1;
                if (!HoldOnRelease)
                {
                    Value = Vector2.zero;
                    handle.rectTransform.anchoredPosition = handleStartPosition;
                }
                return;
            }

            touchId = touch.fingerId;
            activeTouchFound = true;
            UpdateValue(touch.position);
            break;
        }

        if (!activeTouchFound && touchId != -1)
        {
            touchId = -1;
            if (!HoldOnRelease)
            {
                Value = Vector2.zero;
                handle.rectTransform.anchoredPosition = handleStartPosition;
            }
        }
    }

    public void SetLabel(string label)
    {
        GameObject labelObject = new GameObject("Label");
        labelObject.transform.SetParent(transform, false);
        RectTransform rect = labelObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Text text = labelObject.AddComponent<Text>();
        text.text = label;
        text.alignment = TextAnchor.MiddleCenter;
        text.fontSize = 14;
        text.color = new Color(1f, 1f, 1f, 0.6f);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.raycastTarget = false;
    }

    public void SetHandleColor(Color color)
    {
        if (handle != null)
        {
            handle.color = color;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        UpdateValue(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        UpdateValue(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (HoldOnRelease)
        {
            return;
        }

        Value = Vector2.zero;
        handle.rectTransform.anchoredPosition = handleStartPosition;
    }

    private void UpdateValue(PointerEventData eventData)
    {
        UpdateValue(eventData.position);
    }

    private void UpdateValue(Vector2 screenPosition)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(padRect, screenPosition, null, out Vector2 localPoint))
        {
            return;
        }

        Vector2 offset = Vector2.ClampMagnitude(localPoint, radius);
        Value = offset / radius;
        handle.rectTransform.anchoredPosition = offset;
    }
}

public class MobileTouchButton : MonoBehaviour
{
    private System.Action clickAction;
    private RectTransform buttonRect;
    private int touchId = -1;

    public void Initialize(System.Action action)
    {
        clickAction = action;
        buttonRect = GetComponent<RectTransform>();
    }

    private void Update()
    {
        for (int index = 0; index < Input.touchCount; index++)
        {
            Touch touch = Input.GetTouch(index);
            if (touchId != -1 && touch.fingerId != touchId)
            {
                continue;
            }

            if (touchId == -1)
            {
                if (touch.phase != TouchPhase.Began || !RectTransformUtility.RectangleContainsScreenPoint(buttonRect, touch.position, null))
                {
                    continue;
                }

                touchId = touch.fingerId;
                Debug.Log($"MobileTouchButton '{gameObject.name}': press started.");
                continue;
            }

            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(buttonRect, touch.position, null))
                {
                    Debug.Log($"MobileTouchButton '{gameObject.name}': released inside bounds, invoking click action.");
                    clickAction?.Invoke();
                }
                else
                {
                    Debug.Log($"MobileTouchButton '{gameObject.name}': released outside bounds, click cancelled.");
                }

                touchId = -1;
            }

            return;
        }
    }

}