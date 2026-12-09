using System;
using UnityEngine;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Items;

namespace Game.Characters.Presentation
{
    [DisallowMultipleComponent]
    public sealed class CharacterModelComponent : CharacterComponentBase
    {
        [Header("骨架挂点")]
        [SerializeField] private Transform _rightHandWeaponSocket;

        [SerializeField] private Transform _leftHandShieldSocket;

        [SerializeField] private Transform _toolSocket;

        [SerializeField] private Transform _backSocket;

        [Header("单份预装视图")]
        [SerializeField] private MountedView[] _mounted = Array.Empty<MountedView>();

        [SerializeField] private MountedView[] _stowed = Array.Empty<MountedView>();

        private readonly GameObject[] _views = new GameObject[(int)ItemId.ExcavatedLoot + 1];

        private readonly Light[] _lights = new Light[(int)ItemId.ExcavatedLoot + 1];

        private readonly GameObject[] _stowedViews = new GameObject[(int)ItemId.ShortBow + 1];

        private GameObject _rightView;

        private GameObject _leftView;

        private GameObject _backView;

        private GameObject _toolView;

        private ulong _toolExecutionId;

        private Light _torch;

        public bool TorchLit => _torch != null && _torch.enabled && _torch.gameObject.activeInHierarchy;

        internal Transform BackSocket => _backSocket;

        protected override void OnInitialize()
        {
            if (_rightHandWeaponSocket == null || _leftHandShieldSocket == null || _toolSocket == null || _backSocket == null)
            {
                throw new InvalidOperationException("Stage 4 模型缺少骨架挂点。");
            }

            foreach (MountedView mounted in _mounted)
            {
                GameObject view = mounted.Instance;
                int index = (int)mounted.Item;
                Transform parent = view.transform.parent;
                if (_views[index] != null || (parent != _rightHandWeaponSocket && parent != _leftHandShieldSocket && parent != _toolSocket))
                {
                    throw new InvalidOperationException($"Stage 4 视图挂点无效或重复：{mounted.Item}。");
                }

                _views[index] = view;
                _lights[index] = view.GetComponentInChildren<Light>(true);
                view.SetActive(false);
            }

            foreach (MountedView stowed in _stowed)
            {
                GameObject view = stowed.Instance;
                int index = (int)stowed.Item;
                if (_stowedViews[index] != null || view.transform.parent != _backSocket)
                {
                    throw new InvalidOperationException($"Stage 4 背部视图挂点无效或重复：{stowed.Item}。");
                }

                _stowedViews[index] = view;
                view.SetActive(false);
            }
        }

        protected override void OnBindEvents()
        {
            Owner.Equipment.EquipmentChanged += ApplyEquipment;
            Owner.Combat.TorchRaisedChanged += ApplyTorch;
            if (Owner.Interaction != null)
            {
                Owner.Interaction.ToolVisualChanged += ApplyTool;
                if (Owner.Interaction.ToolExecutionId != 0)
                {
                    ApplyTool(Owner.Interaction.ToolItem, Owner.Interaction.ToolExecutionId, true);
                }
            }

            PublishModel();
        }

        protected override void OnUnbindEvents()
        {
            Owner.Equipment.EquipmentChanged -= ApplyEquipment;
            Owner.Combat.TorchRaisedChanged -= ApplyTorch;
            if (Owner.Interaction != null)
            {
                Owner.Interaction.ToolVisualChanged -= ApplyTool;
            }

            ApplyTool(ItemId.None, _toolExecutionId, false);
            ApplyTorch(false);
        }

        public override void ResetComponent()
        {
            ApplyTool(ItemId.None, _toolExecutionId, false);
            PublishModel();
        }

        internal void PublishModel() => ApplyEquipment(Owner.Equipment.Current);

        internal GameObject GetView(ItemId item) => _views[(int)item];

        private void ApplyEquipment(EquipmentSnapshot snapshot)
        {
            ItemId right = snapshot.Right?.Id ?? ItemId.None;
            ItemId left = snapshot.EffectiveLeft?.Id ?? ItemId.None;
            Light light = snapshot.EffectiveLeft != null && snapshot.EffectiveLeft.Glow ? _lights[(int)left] : null;
            if (_torch != light)
            {
                ApplyTorch(false);
                _torch = light;
            }

            bool showHands = _toolView == null;
            SetShown(ref _rightView, showHands ? _views[(int)right] : null);
            SetShown(ref _leftView, showHands ? _views[(int)left] : null);
            SetShown(ref _backView, !showHands && (uint)right < _stowedViews.Length ? _stowedViews[(int)right] : null);
            ApplyTorch(Owner.Combat.TorchRaised);
        }

        private void ApplyTool(ItemId item, ulong executionId, bool active)
        {
            if (!active && (executionId == 0 || executionId != _toolExecutionId))
            {
                return;
            }

            _toolExecutionId = active ? executionId : 0;
            SetShown(ref _toolView, active ? _views[(int)item] : null);
            PublishModel();
        }

        private void ApplyTorch(bool raised)
        {
            raised &= _toolView == null;
            if (_torch != null && _torch.enabled != raised)
            {
                _torch.enabled = raised;
            }
        }

        private static void SetShown(ref GameObject previous, GameObject current)
        {
            if (previous == current)
            {
                return;
            }

            if (previous != null)
            {
                previous.SetActive(false);
            }

            previous = current;
            if (previous != null)
            {
                previous.SetActive(true);
            }
        }

        [Serializable]
        private struct MountedView
        {
            [SerializeField] private ItemId _item;

            [SerializeField] private GameObject _instance;

            internal ItemId Item => _item;

            internal GameObject Instance => _instance;
        }
    }
}
