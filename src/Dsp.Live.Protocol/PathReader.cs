using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dsp.Live.Protocol
{
    /// <summary>Reads one path's text, following it through the program's objects as it goes.</summary>
    internal sealed class PathReader
    {
        private readonly string _text;
        private readonly Func<string, Type?> _findType;
        private readonly ValueConverter _converter;
        private readonly Func<Place, string, object?[], object?> _invoke;
        private int _at;

        public PathReader(string text, Func<string, Type?> findType, ValueConverter converter, Func<Place, string, object?[], object?> invoke)
        {
            _text = text.Trim();
            _findType = findType;
            _converter = converter;
            _invoke = invoke;
        }

        private bool AtEnd => _at >= _text.Length;

        public Place ReadAll()
        {
            var place = ReadPath();
            return AtEnd ? place : throw Wrong($"'{_text[_at]}' wasn't expected at position {_at + 1}");
        }

        private Place ReadPath()
        {
            var place = ReadType();
            while (!AtEnd)
            {
                if (_text[_at] == '.')
                {
                    _at++;
                    place = ReadMember(place);
                }
                else if (_text[_at] == '[')
                {
                    _at++;
                    place = new IndexPlace(place, ReadArguments(']'), _converter);
                }
                else
                {
                    break;
                }
            }
            return place;
        }

        private Place ReadType()
        {
            var name = ReadName();
            var type = _findType(name);
            while (type == null && !AtEnd && _text[_at] == '.')
            {
                _at++;
                name += "." + ReadName();
                type = _findType(name);
            }
            return new TypePlace(type ?? throw Wrong($"there is no type {name}"));
        }

        private Place ReadMember(Place place)
        {
            var name = ReadName();
            if (!AtEnd && _text[_at] == '(')
            {
                _at++;
                return new ValuePlace(_invoke(place, name, ReadArguments(')')), typeof(object));
            }
            var onType = place is TypePlace;
            if (onType && place.Type.IsEnum)
            {
                return new ValuePlace(ValueConverter.ToEnum(name, place.Type), place.Type);
            }
            var member = Members.Find(place.Type, name, onType);
            if (member == null)
            {
                var kind = onType ? "static member" : "member";
                throw Wrong($"{place.Type.Name} has no {kind} {name}. {Members.Suggest(place.Type, name)}");
            }
            return new MemberPlace(place, member);
        }

        private object?[] ReadArguments(char close)
        {
            var arguments = new List<object?>();
            SkipSpaces();
            while (!AtEnd && _text[_at] != close)
            {
                arguments.Add(ReadArgument());
                SkipSpaces();
                if (!AtEnd && _text[_at] == ',')
                {
                    _at++;
                    SkipSpaces();
                }
                else if (!AtEnd && _text[_at] != close)
                {
                    throw Wrong($"'{_text[_at]}' wasn't expected at position {_at + 1}");
                }
            }
            if (AtEnd)
            {
                throw Wrong($"'{close}' is missing");
            }
            _at++;
            return arguments.ToArray();
        }

        private object? ReadArgument()
        {
            var c = _text[_at];
            if (c == '"')
            {
                return ReadText();
            }
            if (char.IsDigit(c) || c == '-')
            {
                return ReadNumber();
            }
            if (ReadWord("true"))
            {
                return true;
            }
            if (ReadWord("false"))
            {
                return false;
            }
            if (ReadWord("null"))
            {
                return null;
            }
            return ReadPath().Get();
        }

        private bool ReadWord(string word)
        {
            var end = _at + word.Length;
            if (string.CompareOrdinal(_text, _at, word, 0, word.Length) != 0 || (end < _text.Length && IsNamePart(_text[end])))
            {
                return false;
            }
            _at = end;
            return true;
        }

        private object ReadNumber()
        {
            var start = _at;
            _at++;
            while (!AtEnd && (char.IsDigit(_text[_at]) || _text[_at] == '.'))
            {
                _at++;
            }
            var number = _text.Substring(start, _at - start);
            if (!AtEnd && (_text[_at] == 'f' || _text[_at] == 'F'))
            {
                _at++;
            }
            if (long.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
            {
                return whole;
            }
            return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction)
                ? fraction
                : throw Wrong($"{number} isn't a number");
        }

        private string ReadText()
        {
            var text = new StringBuilder();
            _at++;
            while (!AtEnd && _text[_at] != '"')
            {
                if (_text[_at] == '\\' && _at + 1 < _text.Length)
                {
                    _at++;
                }
                text.Append(_text[_at]);
                _at++;
            }
            if (AtEnd)
            {
                throw Wrong("a \" is missing");
            }
            _at++;
            return text.ToString();
        }

        private string ReadName()
        {
            var start = _at;
            while (!AtEnd && IsNamePart(_text[_at]))
            {
                _at++;
            }
            return _at > start ? _text.Substring(start, _at - start) : throw Wrong($"a name was expected at position {_at + 1}");
        }

        private void SkipSpaces()
        {
            while (!AtEnd && _text[_at] == ' ')
            {
                _at++;
            }
        }

        private static bool IsNamePart(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_' || c == '+';
        }

        private ToolException Wrong(string problem)
        {
            return new ToolException($"{_text}: {problem}");
        }
    }
}
