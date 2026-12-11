using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

public sealed class GodsPVZR28PlantDrag : MonoBehaviour
{
    // Original Android 1.0.2 MouseManager.FollowMouse_PrefabOnHand.
    private const float HandOffsetY = -0.45f;
    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private MouseManager mouse;
    private Card card;
    private int? finger;
    private bool fromCard;
    private bool leftOrigin;
    private bool device;

    [RuntimeInitializeOnLoadMethod]
    private static void Install()
    {
        if (Application.platform != RuntimePlatform.IPhonePlayer)
            return;

        var root = new GameObject(nameof(GodsPVZR28PlantDrag));
        DontDestroyOnLoad(root);
        root.AddComponent<GodsPVZR28PlantDrag>();
        root.AddComponent<GodsPVZR28SkillDrag>();
    }

    private void LateUpdate()
    {
        if (mouse)
        {
            if (!OwnsHand() || !CanDrag(mouse.board))
            {
                Cancel();
                return;
            }

            // Input indices can shift when a second finger lifts.
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (!finger.HasValue && touch.phase == TouchPhase.Began)
                    finger = touch.fingerId;

                if (touch.fingerId == finger)
                {
                    Continue(touch);
                    return;
                }
            }

            if (finger.HasValue)
                Cancel();
            return;
        }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (touch.phase == TouchPhase.Began && TryBegin(touch))
                return;
        }
    }

    private bool TryBegin(Touch touch)
    {
        GameObject hit = RaycastAt(touch, hits);
        Card pressed = CardAt(hit);
        if (!pressed || !pressed.isOnBank || pressed.cardState != Cardstate.Ready
            || (pressed.cardPlantType == PlantType.Null && pressed.cardDeviceType == DeviceType.None))
            return false;

        Board board = pressed.board;
        if (!CanDrag(board) || board.mouseManager.handItemType != ItemType.None)
            return false;

        pressed.CardOnClick();
        var manager = board.mouseManager;
        if (manager.cardOfBankOnHand != pressed || (!manager.plantPrefabOnHand && !manager.devicePrefabOnHand))
            return false;

        mouse = manager;
        device = manager.devicePrefabOnHand;
        card = pressed;
        finger = touch.fingerId;
        fromCard = true;
        leftOrigin = false;
        Continue(touch);
        return true;
    }

    private void Continue(Touch touch)
    {
        if (!OwnsHand() || !CanDrag(mouse.board) || touch.phase == TouchPhase.Canceled)
        {
            Cancel();
            return;
        }

        Camera camera = Camera.main;
        GameObject preview = device
            ? (mouse.devicePrefabPreview ? mouse.devicePrefabPreview.gameObject : null)
            : (mouse.plantPrefabPreview ? mouse.plantPrefabPreview.gameObject : null);
        if (!camera || !preview)
        {
            Cancel();
            return;
        }

        Vector3 world = camera.ScreenToWorldPoint(touch.position);
        Transform hand = device ? mouse.devicePrefabOnHand.transform : mouse.plantPrefabOnHand.transform;
        hand.position = new Vector3(world.x, world.y + HandOffsetY, 0f);

        BoardConfig config = mouse.board.boardConfig;
        mouse.GridX = config.GetGridX(world.x, world.y);
        mouse.GridY = config.GetGridY(world.x, world.y);

        GameObject hit = RaycastAt(touch, hits);
        Card pointedCard = CardAt(hit);
        leftOrigin |= pointedCard != card;
        if (camera.pixelRect.Contains(touch.position) && !pointedCard
            && (!hit || !hit.GetComponentInParent<Button>()))
        {
            if (device)
                mouse.Update_DevicePrefabOnField();
            else
                mouse.Update_PlantPrefabOnField();
        }
        else
            preview.SetActive(false);

        if (touch.phase == TouchPhase.Ended)
        {
            if (preview.activeSelf)
            {
                // The preview and the game's existing placement handler share these GridX/Y.
                mouse.MouseDown_CardOnCardBank();
                Clear();
            }
            else if (fromCard && !leftOrigin)
            {
                // Keep an ordinary card tap armed for the existing two-tap interaction.
                fromCard = false;
                finger = null;
            }
            else
            {
                Cancel();
            }
        }
    }

    private bool OwnsHand()
    {
        return mouse && card && mouse.handItemType == ItemType.CardOnCardbank
            && mouse.cardOfBankOnHand == card
            && (device ? mouse.devicePrefabOnHand != null : mouse.plantPrefabOnHand != null);
    }

    private static bool CanDrag(Board board)
    {
        return board && board.mouseManager && board.mouseManager.onBoard && board.boardConfig != null
            && !board.gamePause && !board.isFinished && !board.cardBankHidden;
    }

    internal static GameObject RaycastAt(Touch touch, List<RaycastResult> hits)
    {
        var events = EventSystem.current;
        if (!events)
            return null;

        var data = new PointerEventData(events) { position = touch.position, pointerId = touch.fingerId };
        events.RaycastAll(data, hits);
        GameObject hit = hits.Count > 0 ? hits[0].gameObject : null;
        hits.Clear();
        return hit;
    }

    private static Card CardAt(GameObject hit)
    {
        if (!hit)
            return null;

        Button button = hit.GetComponentInParent<Button>();
        if (button)
        {
            if (!button.IsInteractable())
                return null;

            var click = button.onClick;
            for (int i = 0; i < click.GetPersistentEventCount(); i++)
            {
                if (click.GetPersistentMethodName(i) == nameof(Card.CardOnClick)
                    && click.GetPersistentTarget(i) is Card target)
                    return target;
            }
        }

        return hit.GetComponentInParent<Card>();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
            Cancel();
    }

    private void Cancel()
    {
        if (OwnsHand() && mouse.board)
            mouse.DropDownAll();
        Clear();
    }

    private void Clear()
    {
        mouse = null;
        card = null;
        fromCard = false;
        finger = null;
    }
}
