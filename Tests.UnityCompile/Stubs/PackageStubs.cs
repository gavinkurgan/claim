// Signature stubs for Unity PACKAGE / EDITOR APIs used by Vaultbreakers, for the dotnet compile check only.
// Members mirror the real public signatures (Input System 1.x, uGUI 2.0 / TMP, Addressables 2.x, UnityEditor).
// Bodies throw: nothing here ever runs.
#pragma warning disable CS0626, CS0824
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine.InputSystem
{
    public abstract class InputControl { public InputDevice device => throw null; public string path => throw null; }
    public class InputDevice : InputControl { }
    public class Keyboard : InputDevice { public static Keyboard current => throw null; }
    public class Pointer : InputDevice { }
    public class Mouse : Pointer
    {
        public static Mouse current => throw null;
        public Controls.Vector2Control delta => throw null;
        public Controls.Vector2Control position => throw null;
    }
    public class Gamepad : InputDevice { public static Gamepad current => throw null; }
    public enum InputDeviceChange { Added, Removed, Disconnected, Reconnected, Enabled, Disabled, UsageChanged, ConfigurationChanged, SoftReset, HardReset }
    public enum InputActionType { Value, Button, PassThrough }

    public sealed class InputActionMap { public string name => throw null; }

    public sealed class InputAction
    {
        public string name => throw null;
        public InputActionMap actionMap => throw null;
        public event Action<CallbackContext> started;
        public event Action<CallbackContext> performed;
        public event Action<CallbackContext> canceled;
        public void Enable() => throw null;
        public void Disable() => throw null;
        public TValue ReadValue<TValue>() where TValue : struct => throw null;

        public struct CallbackContext
        {
            public InputAction action => throw null;
            public InputControl control => throw null;
            public TValue ReadValue<TValue>() where TValue : struct => throw null;
            public bool performed => throw null;
            public bool canceled => throw null;
        }
    }

    public class InputActionReference : ScriptableObject
    {
        public InputAction action => throw null;
        public static InputActionReference Create(InputAction action) => throw null;
    }

    public class InputActionAsset : ScriptableObject { public InputAction FindAction(string actionNameOrId, bool throwIfNotFound = false) => throw null; }

    public static class InputSystem
    {
        public static event Action<InputDevice, InputDeviceChange> onDeviceChange;
        public static IObservable<InputControl> onAnyButtonPress => throw null;
    }
}

namespace UnityEngine.InputSystem.Controls
{
    public class Vector2Control : InputControl { public Vector2 ReadValue() => throw null; }
}

namespace UnityEngine.InputSystem.Utilities
{
    public static class Observable
    {
        public static IDisposable Call<TValue>(this IObservable<TValue> source, Action<TValue> action) => throw null;
    }
}

namespace UnityEngine.InputSystem.UI
{
    public class InputSystemUIInputModule : UnityEngine.EventSystems.BaseInputModule { }
}

namespace UnityEngine.EventSystems
{
    public class UIBehaviour : MonoBehaviour { }
    public class EventSystem : UIBehaviour
    {
        public static EventSystem current => throw null;
        public bool IsPointerOverGameObject() => throw null;
        public bool IsPointerOverGameObject(int pointerId) => throw null;
    }
    public abstract class BaseInputModule : UIBehaviour { }
    public abstract class BaseRaycaster : UIBehaviour { }
}

namespace UnityEngine.UI
{
    using UnityEngine.EventSystems;
    using UnityEngine.Events;

    public abstract class Graphic : UIBehaviour
    {
        public virtual Color color { get; set; }
        public virtual bool raycastTarget { get; set; }
    }
    public abstract class MaskableGraphic : Graphic { }
    public class Image : MaskableGraphic
    {
        public bool preserveAspect { get; set; }
        public enum Type { Simple, Sliced, Tiled, Filled }
        public enum FillMethod { Horizontal, Vertical, Radial90, Radial180, Radial360 }
        public Sprite sprite { get; set; }
        public Type type { get; set; }
        public FillMethod fillMethod { get; set; }
        public float fillAmount { get; set; }
    }
    public class Selectable : UIBehaviour
    {
        public bool interactable { get; set; }
        public Graphic targetGraphic { get; set; }
    }
    public class Button : Selectable
    {
        public class ButtonClickedEvent : UnityEvent { }
        public ButtonClickedEvent onClick { get; set; }
    }
    public class CanvasScaler : UIBehaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public ScaleMode uiScaleMode { get; set; }
        public Vector2 referenceResolution { get; set; }
        public float matchWidthOrHeight { get; set; }
    }
    public class GraphicRaycaster : BaseRaycaster { }
}

namespace TMPro
{
    public enum TextAlignmentOptions { TopLeft = 257, Top = 258, Center = 514, MidlineLeft = 4097, Midline = 4098 }
    public abstract class TMP_Text : UnityEngine.UI.MaskableGraphic
    {
        public virtual string text { get; set; }
        public float fontSize { get; set; }
        public TextAlignmentOptions alignment { get; set; }
        public void SetText(string sourceText) => throw null;
        public void SetText(string sourceText, float arg0) => throw null;
        public void SetText(string sourceText, float arg0, float arg1) => throw null;
        public void SetText(System.Text.StringBuilder sourceText) => throw null;
    }
    public class TextMeshProUGUI : TMP_Text { }
    public class TMP_Settings : ScriptableObject { }
}

namespace UnityEngine.ResourceManagement.AsyncOperations
{
    public enum AsyncOperationStatus { None, Succeeded, Failed }
    public struct AsyncOperationHandle
    {
        public bool IsDone => throw null;
        public object Result => throw null;
        public AsyncOperationStatus Status => throw null;
        public event Action<AsyncOperationHandle> Completed;
    }
    public struct AsyncOperationHandle<TObject>
    {
        public bool IsDone => throw null;
        public TObject Result => throw null;
        public AsyncOperationStatus Status => throw null;
        public event Action<AsyncOperationHandle<TObject>> Completed;
        public static implicit operator AsyncOperationHandle(AsyncOperationHandle<TObject> obj) => throw null;
    }
}

namespace UnityEngine.AddressableAssets
{
    using UnityEngine.ResourceManagement.AsyncOperations;
    public static class Addressables
    {
        public static AsyncOperationHandle<TObject> LoadAssetAsync<TObject>(object key) => throw null;
        public static AsyncOperationHandle<IList<TObject>> LoadAssetsAsync<TObject>(object key, Action<TObject> callback) => throw null;
        public static AsyncOperationHandle<IList<TObject>> LoadAssetsAsync<TObject>(IEnumerable<object> keys, Action<TObject> callback, MergeMode mode) => throw null;
        public static void Release(AsyncOperationHandle handle) => throw null;
        public enum MergeMode { None, UseFirst, Union, Intersection }
    }
}

// ---- URP (com.unity.render-pipelines.universal): only the members RenderPipelineSetup uses
namespace UnityEngine.Rendering.Universal
{
    public abstract class ScriptableRendererData : ScriptableObject { }
    public class UniversalRendererData : ScriptableRendererData { }
    public class UniversalRenderPipelineAsset : UnityEngine.Rendering.RenderPipelineAsset
    {
        public static UniversalRenderPipelineAsset Create(ScriptableRendererData rendererData = null) => throw null;
        public float shadowDistance { get; set; }
        public int msaaSampleCount { get; set; }
        public override UnityEngine.Rendering.RenderPipeline CreatePipeline() => throw null; // reference assembly exposes it as public
    }
}
