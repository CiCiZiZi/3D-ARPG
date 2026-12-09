using System;
using UnityEngine;

namespace Game.Characters.Core
{
    public abstract class CharacterComponentBase : MonoBehaviour
    {
        private bool _eventsBound;

        public Character Owner { get; private set; }

        public bool IsInitialized { get; private set; }

        protected virtual void OnEnable()
        {
            if (IsInitialized)
            {
                BindEventsInternal();
            }
        }

        protected virtual void OnDisable()
        {
            if (_eventsBound)
            {
                _eventsBound = false;
                OnUnbindEvents();
            }
        }

        // 初始化。
        protected virtual void OnInitialize()
        {
        }

        // 绑定事件。
        protected virtual void OnBindEvents()
        {
        }

        // 解除事件。
        protected virtual void OnUnbindEvents()
        {
        }

        // 重置控制器。
        public virtual void ResetComponent()
        {
        }

        internal void Initialize(Character owner)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            // 先占用 Owner，使 OnInitialize 内的重入也不会再次初始化。
            if (Owner != null)
            {
                if (Owner != owner)
                {
                    throw new InvalidOperationException("角色组件不能同时归属两个角色。");
                }

                return;
            }

            Owner = owner;
            OnInitialize();
            IsInitialized = true;
            if (isActiveAndEnabled)
            {
                BindEventsInternal();
            }
        }

        // 负责绑定角色组件需要监听的事件，并防止同一个组件重复绑定事件。
        private void BindEventsInternal()
        {
            if (!_eventsBound)
            {
                _eventsBound = true;
                OnBindEvents();
            }
        }
    }
}
