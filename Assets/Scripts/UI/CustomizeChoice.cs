using UnityEngine;
using UnityEngine.UI;

public sealed class CustomizeChoice : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image portrait;
    [SerializeField] private Image selectionFrame;
    [SerializeField] private Image equippedFrame;

    internal Button Button => button;
    internal Image Portrait => portrait;
    internal Image SelectionFrame => selectionFrame;
    internal Image EquippedFrame => equippedFrame;
}
