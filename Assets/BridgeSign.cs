using TMPro;
using UnityEngine;

/// Tells how many logs the broken bridge needs.
public class BridgeSign : MonoBehaviour
{
    public TMP_Text count;

    public void SetLogsNeeded(int logs) => count.text = $"x{logs}";
}
