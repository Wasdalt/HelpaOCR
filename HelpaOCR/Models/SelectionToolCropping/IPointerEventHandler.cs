using Avalonia.Input;

namespace HelpaOCR.Models.SelectionToolCropping;

public interface IPointerEventHandler
{
    void HandlePointerPressed(PointerPressedEventArgs args);
    void HandlePointerMoved(PointerEventArgs args);
    void HandlePointerReleased(PointerReleasedEventArgs args);
}