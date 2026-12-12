#if UNITY_EDITOR
using UnityEngine;

// Staged only in the disposable Editor project. The game's mouse polling
// runs in Update, while the iOS gesture controllers consume fingers in LateUpdate.
public sealed class GodsPVZTouchFrameR28 : MonoBehaviour
{
    public System.Action Sample;
    void LateUpdate() { Sample?.Invoke(); }
}
#endif
