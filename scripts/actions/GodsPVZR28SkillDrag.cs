using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class GodsPVZR28SkillDrag : MonoBehaviour
{
    private readonly List<RaycastResult> hits =
        new List<RaycastResult>();
    private MouseManager mouse;
    private Plant owner;
    private Vector2 pressPosition;
    private bool fromSkillButton;
    private int? finger;

    private void LateUpdate()
    {
        if (mouse && !CanAim())
        {
            Cancel();
            return;
        }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (!mouse && touch.phase == TouchPhase.Began && !TryBegin(touch) && !ContinueArmedSkill())
                continue;
            if (mouse && !finger.HasValue && touch.phase == TouchPhase.Began)
                finger = touch.fingerId;
            if (mouse && touch.fingerId == finger)
            {
                Aim(touch);
                return;
            }
        }

        if (mouse && finger.HasValue)
            Cancel();
    }

    private bool TryBegin(Touch touch)
    {
        var hit = GodsPVZR28PlantDrag.RaycastAt(touch, hits);
        var button = hit ? hit.GetComponentInParent<Button>() : null;
        if (!button || !button.IsInteractable())
            return false;

        var page = button.GetComponentInParent<Plant_DetaiPage>();
        if (!page)
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentMethodName(i) == nameof(Plant_DetaiPage.Trigger_PlantSkill))
                    page = button.onClick.GetPersistentTarget(i) as Plant_DetaiPage;
            }
        }
        if (!page || page.skillButton != button || !page.plant || !page.board || page.board.gamePause
            || page.plant.skill == null || !page.plant.skill.needManualSeek)
            return false;

        var manager = page.board.mouseManager;
        if (manager.handItemType != ItemType.None)
            return false;

        var plant = page.plant;
        page.Trigger_PlantSkill();
        if (manager.handItemType != ItemType.PlantSkillCrosshairs || manager.skillOnHandOwnerPlant != plant)
            return false;

        mouse = manager;
        owner = plant;
        pressPosition = touch.position;
        fromSkillButton = true;
        finger = touch.fingerId;
        return true;
    }

    private bool ContinueArmedSkill()
    {
        var board = FindObjectOfType<Board>();
        if (!board || board.gamePause || board.isFinished || !board.mouseManager
            || board.mouseManager.handItemType != ItemType.PlantSkillCrosshairs
            || !board.mouseManager.skillOnHandOwnerPlant)
            return false;

        mouse = board.mouseManager;
        owner = mouse.skillOnHandOwnerPlant;
        return true;
    }

    private void Aim(Touch touch)
    {
        Camera camera = Camera.main;
        if (touch.phase == TouchPhase.Canceled || !camera || !mouse.plantSkillCrosshairs)
        {
            Cancel();
            return;
        }

        Vector3 point = camera.ScreenToWorldPoint(touch.position);
        point.z = 0f;
        mouse.mouseWorldPosition = point;
        mouse.fX = point.x;
        mouse.fY = point.y;

        // The original mortar clamps its first skill's reticle to attack range.
        Vector3 reticle = owner.ID == 4 && owner.skill.ID == 1
            ? owner.attackRangeUIController.GetAttackRange(1).RestraintTargetPosition(point)
            : point;
        mouse.plantSkillCrosshairs.transform.position = reticle;
        mouse.Update_SkillOnHand();

        var hit = GodsPVZR28PlantDrag.RaycastAt(touch, hits);
        var button = hit ? hit.GetComponentInParent<Button>() : null;
        if (touch.phase != TouchPhase.Ended)
            return;

        var events = EventSystem.current;
        int slop = events ? events.pixelDragThreshold : 0;
        if (fromSkillButton && (touch.position - pressPosition).sqrMagnitude <= slop * slop)
        {
            // A tap leaves the original crosshair armed for the next touch.
            finger = null;
            fromSkillButton = false;
        }
        else if (camera.pixelRect.Contains(touch.position) && !button)
        {
            mouse.MouseDown_PlantSkillCrosshairs();
            Clear();
        }
        else
        {
            Cancel();
        }
    }

    private bool CanAim()
    {
        return OwnsSkill() && mouse.board && !mouse.board.gamePause && !mouse.board.isFinished;
    }

    private bool OwnsSkill()
    {
        return mouse && owner && mouse.handItemType == ItemType.PlantSkillCrosshairs
            && mouse.skillOnHandOwnerPlant == owner;
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
            Cancel();
    }

    private void Cancel()
    {
        if (OwnsSkill() && mouse.board)
            mouse.DropDownAll();
        Clear();
    }

    private void Clear()
    {
        mouse = null;
        owner = null;
        fromSkillButton = false;
        finger = null;
    }
}
