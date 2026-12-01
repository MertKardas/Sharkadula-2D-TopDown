using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SharkSave {
    // A component's [Save] fields and properties, saved as one ISavable keyed by the component's type name.
    internal sealed class MemberSavable : ISavable {
        private sealed class Member {
            public string Key;
            public Type Type;
            public Func<object, object> Get;
            public Action<object, object> Set;
        }

        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static readonly Dictionary<Type, Member[]> Cache = new();
        private readonly Component _target;
        private readonly Member[] _members;

        private MemberSavable(Component target, Member[] members) {
            _target = target;
            _members = members;
        }

        public string SaveKey => _target.GetType().Name;
        public Type StateType => typeof(JObject);

        public object CaptureState() {
            var state = new JObject();
            foreach (var member in _members) state[member.Key] = SaveSerializer.ToToken(member.Get(_target));
            return state;
        }

        // Members missing from the save keep their current value.
        public void RestoreState(object state) {
            if (state is not JObject saved) return;
            foreach (var member in _members)
                if (saved.TryGetValue(member.Key, out var token))
                    member.Set(_target, SaveSerializer.FromToken(token, member.Type));
        }

        public static bool HasMembers(Type type) => MembersOf(type).Length > 0;

        // Null when the component has no [Save] members.
        public static MemberSavable For(Component component) {
            var members = MembersOf(component.GetType());
            return members.Length > 0 ? new MemberSavable(component, members) : null;
        }

        private static Member[] MembersOf(Type type) {
            if (Cache.TryGetValue(type, out var cached)) return cached;
            var members = new List<Member>();
            var keys = new HashSet<string>(StringComparer.Ordinal);

            void Add(MemberInfo info, Type valueType, Func<object, object> get, Action<object, object> set) {
                var attribute = info.GetCustomAttribute<SaveAttribute>();
                if (attribute == null) return;
                var name = $"{type.Name}.{info.Name}";
                if (info is PropertyInfo property && (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0))
                    throw new InvalidOperationException($"[Save] property '{name}' needs a getter and a setter.");
                var wrapped = ValueProperty(valueType);
                if (typeof(UnityEngine.Object).IsAssignableFrom(wrapped?.PropertyType ?? valueType))
                    throw new InvalidOperationException($"[Save] '{name}' cannot hold a Unity object reference.");
                var key = string.IsNullOrEmpty(attribute.Key) ? info.Name : attribute.Key;
                if (!keys.Add(key)) throw new InvalidOperationException($"[Save] key '{key}' is used twice on {type.Name}.");
                if (wrapped == null) {
                    members.Add(new Member { Key = key, Type = valueType, Get = get, Set = set });
                    return;
                }
                object Wrapper(object target) => get(target) ?? throw new InvalidOperationException($"[Save] '{name}' is null.");
                members.Add(new Member {
                    Key = key, Type = wrapped.PropertyType,
                    Get = target => wrapped.GetValue(Wrapper(target)),
                    Set = (target, value) => wrapped.SetValue(Wrapper(target), value)
                });
            }

            // Private members of base classes are only visible on their declaring type.
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType) {
                foreach (var field in t.GetFields(Declared)) Add(field, field.FieldType, field.GetValue, field.SetValue);
                foreach (var property in t.GetProperties(Declared)) Add(property, property.PropertyType, property.GetValue, property.SetValue);
            }
            return Cache[type] = members.ToArray();
        }

        // NetworkVariable<T>-style wrapper: a generic class with a public read/write T Value. The value is saved, not the wrapper.
        private static PropertyInfo ValueProperty(Type type) {
            if (!type.IsClass || !type.IsGenericType || type.GetGenericArguments().Length != 1) return null;
            var value = type.GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
            return value != null && value.GetGetMethod() != null && value.GetSetMethod() != null
                   && value.PropertyType == type.GetGenericArguments()[0] ? value : null;
        }
    }
}
