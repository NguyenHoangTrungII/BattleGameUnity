using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Battle.Client
{
    /// <summary>Nhận cú bấm trên một nút menu: chuột trái = +1, chuột phải = −1.</summary>
    sealed class MenuClick : MonoBehaviour, IPointerClickHandler
    {
        public Action<int> Clicked;
        public void OnPointerClick(PointerEventData e) => Clicked?.Invoke(e.button == PointerEventData.InputButton.Right ? -1 : 1);
    }
}
