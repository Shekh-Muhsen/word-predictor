using System.Runtime.InteropServices;

namespace WordPredictor.Native;

/// <summary>
/// The few UI Automation calls the caret lookup needs, straight from the Windows COM API
/// (UIAutomationCore.dll). Using it directly instead of WPF's managed client keeps WPF, and
/// the memory it costs, out of the process. Unused vtable slots are declared as placeholders.
/// </summary>
internal static class UiAutomation
{
    public const int UIA_TextPatternId = 10014;
    public const int UIA_IsPasswordPropertyId = 30019;

    private static IUIAutomation? _automation;

    /// <summary>Shared automation object (free-threaded); null if UI Automation is unavailable.</summary>
    public static IUIAutomation? Instance
    {
        get
        {
            if (_automation != null) return _automation;
            try { _automation = (IUIAutomation)new CUIAutomation(); }
            catch { _automation = null; }
            return _automation;
        }
    }

    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")]
    private class CUIAutomation { }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomation
    {
        void _CompareElements();
        void _CompareRuntimeIds();
        void _GetRootElement();
        void _ElementFromHandle();
        void _ElementFromPoint();
        IUIAutomationElement GetFocusedElement();
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationElement
    {
        void _SetFocus();
        void _GetRuntimeId();
        void _FindFirst();
        void _FindAll();
        void _FindFirstBuildCache();
        void _FindAllBuildCache();
        void _BuildUpdatedCache();
        [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValue(int propertyId);
        void _GetCurrentPropertyValueEx();
        void _GetCachedPropertyValue();
        void _GetCachedPropertyValueEx();
        void _GetCurrentPatternAs();
        void _GetCachedPatternAs();
        [return: MarshalAs(UnmanagedType.IUnknown)] object? GetCurrentPattern(int patternId);
    }

    [ComImport, Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationTextPattern
    {
        void _RangeFromPoint();
        void _RangeFromChild();
        IUIAutomationTextRangeArray GetSelection();
    }

    [ComImport, Guid("ce4ae76a-e717-4c98-81ea-47371d028eb6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationTextRangeArray
    {
        int Length { get; }
        IUIAutomationTextRange GetElement(int index);
    }

    [ComImport, Guid("a543cc6a-f4ae-494b-8239-c814481187a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IUIAutomationTextRange
    {
        IUIAutomationTextRange Clone();
        void _Compare();
        void _CompareEndpoints();
        void _ExpandToEnclosingUnit();
        void _FindAttribute();
        void _FindText();
        void _GetAttributeValue();
        [return: MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_R8)] double[] GetBoundingRectangles();
        void _GetEnclosingElement();
        void _GetText();
        void _Move();
        int MoveEndpointByUnit(int endpoint, int unit, int count); // endpoint 0 = start, unit 0 = character
    }
}
