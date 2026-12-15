using System;
using System.Linq;
using System.Reflection;

namespace Dsp.Live.Protocol
{
    /// <summary>Somewhere a value sits. Setting inside a struct writes the changed struct back to where it sits.</summary>
    internal abstract class Place
    {
        public abstract Type Type { get; }

        public virtual bool CanSet => true;

        public abstract object? Get();

        public abstract void Set(object? value);
    }

    /// <summary>A type itself, whose static members a path goes on to.</summary>
    internal sealed class TypePlace : Place
    {
        public TypePlace(Type type)
        {
            Type = type;
        }

        public override Type Type { get; }

        public override bool CanSet => false;

        public override object? Get()
        {
            return Type;
        }

        public override void Set(object? value)
        {
            throw new ToolException($"{Type.Name} is a type, not a value to set");
        }
    }

    /// <summary>A value held only here, such as what a call returned.</summary>
    internal sealed class ValuePlace : Place
    {
        private object? _value;

        public ValuePlace(object? value, Type declared)
        {
            _value = value;
            Type = value?.GetType() ?? declared;
        }

        public override Type Type { get; }

        public override bool CanSet => false;

        public override object? Get()
        {
            return _value;
        }

        public override void Set(object? value)
        {
            _value = value;
        }
    }

    internal sealed class MemberPlace : Place
    {
        private readonly Place _owner;
        private readonly MemberInfo _member;

        public MemberPlace(Place owner, MemberInfo member)
        {
            _owner = owner;
            _member = member;
        }

        /// <summary>What the member takes when it is a value, and what it holds when it is an object.</summary>
        public override Type Type
        {
            get
            {
                var declared = Members.TypeOf(_member);
                return declared.IsValueType ? declared : Get()?.GetType() ?? declared;
            }
        }

        public override bool CanSet => _member is FieldInfo || ((PropertyInfo)_member).CanWrite;

        public override object? Get()
        {
            var owner = Owner();
            return _member is FieldInfo field ? field.GetValue(owner) : ((PropertyInfo)_member).GetValue(owner, null);
        }

        public override void Set(object? value)
        {
            if (!CanSet)
            {
                throw new ToolException($"{_member.DeclaringType!.Name}.{_member.Name} can't be set");
            }
            var owner = Owner();
            if (_member is FieldInfo field)
            {
                field.SetValue(owner, value);
            }
            else
            {
                ((PropertyInfo)_member).SetValue(owner, value, null);
            }
            if (owner != null && owner.GetType().IsValueType)
            {
                _owner.Set(owner);
            }
        }

        private object? Owner()
        {
            if (Members.IsStatic(_member))
            {
                return null;
            }
            return _owner.Get() ?? throw new ToolException($"There is nothing to read {_member.Name} from (null {_owner.Type.Name})");
        }
    }

    /// <summary>An array's element, or what an object's indexer gives.</summary>
    internal sealed class IndexPlace : Place
    {
        private readonly Place _owner;
        private readonly object _container;
        private readonly object?[] _index;
        private readonly PropertyInfo? _indexer;

        public IndexPlace(Place owner, object?[] index, ValueConverter converter)
        {
            _owner = owner;
            _container = owner.Get() ?? throw new ToolException($"There is nothing to index (null {owner.Type.Name})");
            if (_container is Array array)
            {
                if (index.Length != array.Rank)
                {
                    throw new ToolException($"This array takes {array.Rank} indexes, not {index.Length}");
                }
                _index = index.Select(i => converter.From(i, typeof(int))).ToArray();
                for (var i = 0; i < _index.Length; i++)
                {
                    if ((int)_index[i]! < 0 || (int)_index[i]! >= array.GetLength(i))
                    {
                        throw new ToolException($"Index {_index[i]} is outside 0 to {array.GetLength(i) - 1}");
                    }
                }
                return;
            }
            _indexer = _container
                .GetType()
                .GetProperties()
                .FirstOrDefault(p => p.GetIndexParameters().Length == index.Length && index.Length > 0);
            if (_indexer == null)
            {
                throw new ToolException($"A {_container.GetType().Name} has no index");
            }
            var parameters = _indexer.GetIndexParameters();
            _index = index.Select((v, i) => converter.From(v, parameters[i].ParameterType)).ToArray();
        }

        public override Type Type
        {
            get
            {
                var declared = _indexer?.PropertyType ?? _container.GetType().GetElementType()!;
                return declared.IsValueType ? declared : Get()?.GetType() ?? declared;
            }
        }

        public override bool CanSet => _indexer == null || _indexer.CanWrite;

        public override object? Get()
        {
            if (_container is Array array)
            {
                return array.GetValue(_index.Cast<int>().ToArray());
            }
            try
            {
                return _indexer!.GetValue(_container, _index);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                throw new ToolException($"Reading [{string.Join(", ", _index)}] failed: {e.InnerException.Message}");
            }
        }

        public override void Set(object? value)
        {
            if (_container is Array array)
            {
                array.SetValue(value, _index.Cast<int>().ToArray());
                return;
            }
            if (!CanSet)
            {
                throw new ToolException($"A {_container.GetType().Name}'s entries can't be set");
            }
            _indexer!.SetValue(_container, value, _index);
            if (_container.GetType().IsValueType)
            {
                _owner.Set(_container);
            }
        }
    }
}
