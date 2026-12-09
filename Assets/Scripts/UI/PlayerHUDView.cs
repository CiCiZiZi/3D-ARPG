using System;
using UnityEngine;
using UnityEngine.UI;
using Game.Characters.Combat;
using Game.Characters.Controllers;
using Game.Characters.Core;
using Game.Characters.Equipment;
using Game.Characters.Interaction;
using Game.Characters.Inventory;
using Game.Characters.Status;
using Game.Items;
using Game.World;

namespace Game.UI
{
    [DisallowMultipleComponent]
    public sealed class PlayerHUDView : MonoBehaviour
    {
        private static readonly string[] ItemNames = Enum.GetNames(typeof(ItemId));

        private static readonly string[] Counts = BuildCountLabels();

        private static readonly Color Selected = new Color(0.36f, 0.43f, 0.26f, 1f);

        private static readonly Color Unselected = new Color(0.13f, 0.17f, 0.20f, 0.94f);

        [Header("玩家与资源条")]
        [SerializeField] private Character _initialCharacter;

        [SerializeField] private Image _health;

        [SerializeField] private Image _stamina;

        [SerializeField] private Text _weaponLabel;

        [SerializeField] private Text _shieldLabel;

        [Header("探索状态")]
        [SerializeField] private Image _focus;

        [SerializeField] private RectTransform _rally;

        [SerializeField] private Image[] _statusBars;

        [SerializeField] private Image[] _armorIcons;

        [SerializeField] private GameObject _leftHidden;

        [SerializeField] private Image _foodCooldown;

        [SerializeField] private Text _feedbackLabel;

        [SerializeField] private Text[] _runeLabels;

        [Header("背包与快捷栏")]
        [SerializeField] private GameObject _inventoryPanel;

        [SerializeField] private Image[] _inventoryIcons;

        [SerializeField] private Image[] _inventoryHighlights;

        [SerializeField] private Text[] _inventoryCounts;

        [SerializeField] private Text _inventorySelection;

        [SerializeField] private Image[] _shortcutIcons;

        [SerializeField] private Image[] _shortcutHighlights;

        [SerializeField] private Text[] _shortcutCounts;

        [Header("投射物池")]
        [SerializeField] private Stage4World _whiteboxWorld;

        [SerializeField] private Text _arrowCount;

        [SerializeField] private Text _bombCount;

        [SerializeField] private GameObject _infiniteArrows;

        private readonly StatusSnapshot[] _statuses = new StatusSnapshot[4];

        private readonly Sprite[] _equippedArmor = new Sprite[4];

        private readonly RuneDefinition[] _runes = new RuneDefinition[4];

        private uint _generation;

        private float _hp;

        private float _maxHp;

        private float _rallyAmount;

        private int _selectedInventoryIndex = -1;

        private ProjectileSystem _pool;

        public Character Source { get; private set; }

        public float HealthFill { get; private set; }

        public float StaminaFill { get; private set; }

        public float FocusFill { get; private set; }

        public float CurrentFocus { get; private set; }

        public float MaxFocus { get; private set; }

        public float RallyStartFill { get; private set; }

        public float RallyEndFill { get; private set; }

        public float FoodCooldownRemaining { get; private set; }

        public float FoodCooldownFill { get; private set; }

        public Stage4Feedback LastFeedback { get; private set; }

        public WeaponDefinition Weapon { get; private set; }

        public ShieldDefinition Shield { get; private set; }

        public EquipmentSnapshot Equipment { get; private set; }

        public bool LeftHandHidden => Equipment.LeftHidden;

        private void OnEnable() => Bind(_initialCharacter);

        private void Start() => BindProjectilePool();

        private void OnDisable()
        {
            Character resume = Source != null ? Source : _initialCharacter;
            Unbind();
            _initialCharacter = resume;
        }

        private void OnDestroy() => Unbind();

        public void Bind(Character character)
        {
            Unbind();
            _initialCharacter = character;
            if (character == null || !isActiveAndEnabled)
            {
                return;
            }

            character.InitializeComponents();
            Source = character;
            ReadSnapshot();
            character.Health.HealthChanged += OnHealth;
            character.Health.RallyChanged += OnRally;
            character.Health.Died += OnDied;
            character.Stamina.StaminaChanged += OnStamina;
            if (character.Equipment != null)
            {
                character.Equipment.EquipmentChanged += OnEquipment;
            }

            if (character.StatusEffects != null)
            {
                character.StatusEffects.StatusChanged += OnStatus;
            }

            if (character.Focus != null)
            {
                character.Focus.FocusChanged += OnFocus;
            }

            if (character.Inventory != null)
            {
                character.Inventory.FoodCooldownChanged += OnFoodCooldown;
                character.Inventory.InventoryChanged += OnInventory;
                if (character.Controller is PlayerController player)
                {
                    player.InventoryOpenChanged += OnInventoryOpen;
                    OnInventoryOpen(player.InventoryOpen);
                }

                BindProjectilePool();
                OnInventory();
            }

            if (character.Actions != null)
            {
                character.Actions.Feedback += OnFeedback;
            }
        }

        public void Unbind()
        {
            if (Source != null)
            {
                Unsubscribe(Source);
            }

            Source = _initialCharacter = null;
            _generation = 0;
            ClearEquipment();
            ClearStage4Snapshot();
            OnInventoryOpen(false);
            OnHealth(0f, 0f);
            OnStamina(0f, 0f);
        }

        public StatusSnapshot GetStatus(DamageBuildupType type) => _statuses[(int)type];

        public bool IsStatusActive(DamageBuildupType type) => GetStatus(type).Active;

        public Sprite GetArmorIcon(EquipmentSlot slot) => (uint)slot < (uint)_equippedArmor.Length ? _equippedArmor[(int)slot] : null;

        public RuneDefinition GetWeaponRune(int index) => (uint)index < 2u ? _runes[index] : null;

        public RuneDefinition GetUtilityRune(int index) => (uint)index < 2u ? _runes[index + 2] : null;

        public void ToggleInventory()
        {
            if (Source != null && Source.IsAlive && Source.Inventory != null && Source.Controller is PlayerController player)
            {
                player.SetInventoryOpen(!player.InventoryOpen);
            }
        }

        public void SelectInventorySlot(int index)
        {
            CharacterInventoryComponent bag = Source?.Inventory;
            if (bag == null || (uint)index >= bag.Capacity)
            {
                return;
            }

            _selectedInventoryIndex = _selectedInventoryIndex == index || bag.GetSlot(index).Count == 0 ? -1 : index;
            RefreshInventorySelection(bag);
        }

        public void AssignFoodSlot()
        {
            if (Source != null && Source.IsAlive && Source.Inventory is CharacterInventoryComponent bag
                && !bag.SetFoodSlot(SelectedItem(bag)))
            {
                Source.Actions.ReportStage4Feedback(Stage4Feedback.Reason.IncompatibleSlot, SelectedItem(bag));
            }
        }

        public void AssignQuickSlot(int index)
        {
            if (Source != null && Source.IsAlive && Source.Inventory is CharacterInventoryComponent bag
                && !bag.SetQuickSlot(index, SelectedItem(bag)))
            {
                Source.Actions.ReportStage4Feedback(Stage4Feedback.Reason.IncompatibleSlot, SelectedItem(bag));
            }
        }

        public void SelectQuickSlot(int index)
        {
            if (Source != null && Source.IsAlive && Source.Inventory != null)
            {
                Source.Inventory.SelectQuickSlot(index);
            }
        }

        public void UseEquipmentSlot(int index)
        {
            if (Source == null || !Source.IsAlive || Source.Inventory == null)
            {
                return;
            }

            ItemId item = SelectedItem(Source.Inventory);
            EquipmentSlot slot = (EquipmentSlot)index;
            bool equipped = item == ItemId.None ? Source.Equipment.TryUnequip(slot) : Source.Equipment.TryEquip(slot, item);
            if (!equipped && item != ItemId.None)
            {
                Source.Actions.ReportStage4Feedback(Stage4Feedback.Reason.IncompatibleSlot, item);
            }
        }

        private void ReadSnapshot()
        {
            _generation = Source.LifeGeneration;
            OnHealth(Source.Health.CurrentHP, Source.Health.MaxHP);
            OnStamina(Source.Stamina.CurrentStamina, Source.Stamina.MaxStamina);
            if (Source.Stats != null && !Source.IsAlive)
            {
                return;
            }

            if (Source.Equipment != null)
            {
                OnEquipment(Source.Equipment.Current);
            }
            else
            {
                RefreshLegacyEquipment();
            }

            OnFocus(Source.Focus?.CurrentFocus ?? 0f, Source.Focus?.MaxFocus ?? 0f);
            OnRally(Source.Health.RallyAmount);
            OnFoodCooldown(Source.Inventory?.FoodCooldownRemaining ?? 0f);
            OnFeedback(Source.Actions?.LastFeedback ?? default);
            if (Source.StatusEffects != null)
            {
                for (int index = 0; index < _statuses.Length; index++)
                {
                    OnStatus(Source.StatusEffects.GetStatus((DamageBuildupType)index));
                }
            }
        }

        private void Unsubscribe(Character character)
        {
            character.Health.HealthChanged -= OnHealth;
            character.Health.RallyChanged -= OnRally;
            character.Health.Died -= OnDied;
            character.Stamina.StaminaChanged -= OnStamina;
            if (character.Equipment != null)
            {
                character.Equipment.EquipmentChanged -= OnEquipment;
            }

            if (character.StatusEffects != null)
            {
                character.StatusEffects.StatusChanged -= OnStatus;
            }

            if (character.Focus != null)
            {
                character.Focus.FocusChanged -= OnFocus;
            }

            if (character.Inventory != null)
            {
                character.Inventory.FoodCooldownChanged -= OnFoodCooldown;
                character.Inventory.InventoryChanged -= OnInventory;
                if (character.Controller is PlayerController player)
                {
                    player.InventoryOpenChanged -= OnInventoryOpen;
                }

                if (_pool != null)
                {
                    _pool.Changed -= OnProjectilePool;
                    _pool = null;
                }
            }

            if (character.Actions != null)
            {
                character.Actions.Feedback -= OnFeedback;
            }
        }

        private void ClearEquipment()
        {
            Equipment = default;
            Weapon = null;
            Shield = null;
            SetLabel(_weaponLabel, string.Empty);
            SetLabel(_shieldLabel, string.Empty);
            SetVisible(_leftHidden, false);
            for (int index = 0; index < _equippedArmor.Length; index++)
            {
                SetArmorIcon(index, null);
            }

            for (int index = 0; index < _runes.Length; index++)
            {
                SetRune(index, null);
            }
        }

        private void ClearStage4Snapshot()
        {
            OnFocus(0f, 0f);
            OnRally(0f);
            OnFoodCooldown(0f);
            OnFeedback(default);
            for (int index = 0; index < _statuses.Length; index++)
            {
                OnStatus(new StatusSnapshot((DamageBuildupType)index, 0f, 0f, false, 0f));
            }
        }

        private void RefreshLegacyEquipment()
        {
            Weapon = Source.Combat.Weapon;
            Shield = Source.Combat.Shield;
            SetLabel(_weaponLabel, "血锈剑");
            SetLabel(_shieldLabel, Shield == null ? "无盾" : Shield.ShieldType == 34 ? "冰川大盾" : "木盾");
        }

        private void OnEquipment(EquipmentSnapshot equipment)
        {
            if (!Source.IsAlive)
            {
                return;
            }

            Equipment = equipment;
            Weapon = Source.Combat.Weapon;
            Shield = Source.Combat.Shield;
            SetLabel(_weaponLabel, equipment.Right?.Id switch
            {
                ItemId.Sword => "血锈剑",
                ItemId.Greatsword => "碎阳巨剑",
                ItemId.ShortBow => "短弓",
                _ => "空手"
            });
            SetLabel(_shieldLabel, equipment.EffectiveLeft?.Id switch
            {
                ItemId.WoodenShield => "木盾",
                ItemId.GlacialGreatshield => "冰川大盾",
                ItemId.Torch => "火把",
                _ => string.Empty
            });
            SetVisible(_leftHidden, equipment.LeftHidden);
            for (int index = 0; index < _equippedArmor.Length; index++)
            {
                SetArmorIcon(index, Source.Equipment.GetEquipped((EquipmentSlot)index)?.Icon);
            }

            for (int index = 0; index < _runes.Length; index++)
            {
                SetRune(index, Source.Runes?.GetRune(index));
            }
        }

        private void OnHealth(float current, float max)
        {
            _hp = current;
            _maxHp = max;
            HealthFill = Fraction(current, max);
            SetFill(_health, HealthFill);
            RefreshRally();
            if (Source != null && _generation != Source.LifeGeneration)
            {
                _generation = Source.LifeGeneration;
                if (Source.Equipment == null)
                {
                    RefreshLegacyEquipment();
                }

                OnFeedback(default);
            }
        }

        private void OnStamina(float current, float max)
        {
            StaminaFill = Fraction(current, max);
            SetFill(_stamina, StaminaFill);
        }

        private void OnFocus(float current, float max)
        {
            CurrentFocus = current;
            MaxFocus = max;
            FocusFill = Fraction(current, max);
            SetFill(_focus, FocusFill);
        }

        private void OnRally(float amount)
        {
            _rallyAmount = amount;
            RefreshRally();
        }

        private void RefreshRally()
        {
            bool visible = _maxHp > 0f && _rallyAmount > 0f;
            RallyStartFill = visible ? HealthFill : 0f;
            RallyEndFill = visible ? Fraction(_hp + _rallyAmount, _maxHp) : 0f;
            if (_rally != null)
            {
                _rally.anchorMin = new Vector2(RallyStartFill, 0f);
                _rally.anchorMax = new Vector2(RallyEndFill, 1f);
                SetVisible(_rally.gameObject, visible);
            }
        }

        private void OnStatus(StatusSnapshot status)
        {
            int index = (int)status.Type;
            _statuses[index] = status;
            if (_statusBars != null && index < _statusBars.Length && _statusBars[index] is Image image)
            {
                image.fillAmount = status.Normalized;
                Color color = image.color;
                color.a = status.Active ? 1f : 0.6f;
                image.color = color;
            }
        }

        private void OnFoodCooldown(float remaining)
        {
            FoodCooldownRemaining = remaining;
            FoodCooldownFill = Fraction(remaining, CharacterInventoryComponent.FoodCooldownDuration);
            SetFill(_foodCooldown, FoodCooldownFill);
        }

        private void OnFeedback(Stage4Feedback feedback)
        {
            LastFeedback = feedback;
            SetLabel(_feedbackLabel, feedback.Code switch
            {
                Stage4Feedback.Reason.InventoryFull => "背包已满",
                Stage4Feedback.Reason.FoodOnCooldown => "食物冷却中",
                Stage4Feedback.Reason.NoAmmo => "没有箭矢",
                Stage4Feedback.Reason.PoolFull => "投射物数量已达上限",
                Stage4Feedback.Reason.ToolRequired => "缺少采集工具",
                Stage4Feedback.Reason.NoWhisperRegistered => "尚未登记低语点",
                Stage4Feedback.Reason.BlockedDestination => "落点受阻",
                Stage4Feedback.Reason.IncompatibleSlot => "装备栏不匹配",
                Stage4Feedback.Reason.ActionBusy => "当前动作尚未完成",
                Stage4Feedback.Reason.NoFocus => "专注不足",
                Stage4Feedback.Reason.WrongWeapon => "武器不匹配",
                _ => string.Empty
            });
        }

        private void OnDied()
        {
            OnHealth(0f, 0f);
            if (Source.Stats != null)
            {
                ClearStage4Snapshot();
                ClearEquipment();
            }
        }

        private void OnInventoryOpen(bool open)
        {
            _selectedInventoryIndex = -1;
            SetVisible(_inventoryPanel, open);
            if (open)
            {
                OnInventory();
            }
        }

        private void OnInventory()
        {
            CharacterInventoryComponent bag = Source.Inventory;
            if (_shortcutIcons?.Length == CharacterInventoryComponent.QuickSlotCount + 1)
            {
                SetSlot(_shortcutIcons[0], _shortcutCounts[0], bag.FoodSlot, bag.Count(bag.FoodSlot));
                for (int i = 0; i < CharacterInventoryComponent.QuickSlotCount; i++)
                {
                    ItemId item = bag.GetQuickSlot(i);
                    SetSlot(_shortcutIcons[i + 1], _shortcutCounts[i + 1], item, bag.Count(item));
                    _shortcutHighlights[i].color = i == bag.SelectedQuickIndex ? Selected : Unselected;
                }
            }

            if (_inventoryPanel != null && _inventoryPanel.activeSelf)
            {
                for (int i = 0; i < bag.Capacity; i++)
                {
                    ItemStack entry = bag.GetSlot(i);
                    SetSlot(_inventoryIcons[i], _inventoryCounts[i], entry.Item, entry.Count);
                }

                RefreshInventorySelection(bag);
            }

            SetVisible(_infiniteArrows, bag.InfiniteArrows);
        }

        private void RefreshInventorySelection(CharacterInventoryComponent bag)
        {
            ItemId item = SelectedItem(bag);
            if (item == ItemId.None)
            {
                _selectedInventoryIndex = -1;
            }

            for (int i = 0; i < _inventoryHighlights.Length; i++)
            {
                _inventoryHighlights[i].color = i == _selectedInventoryIndex ? Selected : Unselected;
            }

            SetLabel(_inventorySelection, item == ItemId.None ? "选择背包物品" : ItemNames[(int)item]);
        }

        private ItemId SelectedItem(CharacterInventoryComponent bag) =>
            _selectedInventoryIndex >= 0 ? bag.GetSlot(_selectedInventoryIndex).Item : ItemId.None;

        private void SetSlot(Image icon, Text quantity, ItemId item, int count)
        {
            Sprite sprite = Source.Equipment.FindItem(item)?.Icon;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
            SetLabel(quantity, item == ItemId.None ? string.Empty : Counts[count]);
        }

        private void BindProjectilePool()
        {
            if (Source?.Inventory != null && _pool == null && _whiteboxWorld?.Projectiles != null)
            {
                _pool = _whiteboxWorld.Projectiles;
                _pool.Changed += OnProjectilePool;
                OnProjectilePool();
            }
        }

        private void OnProjectilePool()
        {
            SetLabel(_arrowCount, Counts[_pool.Count(ProjectileKind.Arrow, true)]);
            SetLabel(_bombCount, Counts[_pool.Count(ProjectileKind.Bomb, true)]);
        }

        private static string[] BuildCountLabels()
        {
            var labels = new string[CharacterInventoryComponent.SlotCount * 99 + 1];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return labels;
        }

        private void SetArmorIcon(int index, Sprite sprite)
        {
            _equippedArmor[index] = sprite;
            if (_armorIcons != null && index < _armorIcons.Length && _armorIcons[index] is Image image)
            {
                image.sprite = sprite;
                image.enabled = sprite != null;
            }
        }

        private void SetRune(int index, RuneDefinition rune)
        {
            _runes[index] = rune;
            if (_runeLabels != null && index < _runeLabels.Length)
            {
                SetLabel(_runeLabels[index], rune?.Kind switch
                {
                    RuneDefinition.RuneKind.ChargeStrike => "蓄力击",
                    RuneDefinition.RuneKind.FireDash => "火冲",
                    RuneDefinition.RuneKind.BreakerThrust => "破势突刺",
                    RuneDefinition.RuneKind.FireSlam => "火焰重砸",
                    RuneDefinition.RuneKind.Return => "回返",
                    RuneDefinition.RuneKind.Heal => "治疗",
                    _ => string.Empty
                });
            }
        }

        private static float Fraction(float current, float max) => max > 0f ? Mathf.Clamp01(current / max) : 0f;

        private static void SetFill(Image image, float fill)
        {
            if (image != null)
            {
                image.fillAmount = fill;
            }
        }

        private static void SetLabel(Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private static void SetVisible(GameObject view, bool visible)
        {
            if (view != null && view.activeSelf != visible)
            {
                view.SetActive(visible);
            }
        }
    }
}
