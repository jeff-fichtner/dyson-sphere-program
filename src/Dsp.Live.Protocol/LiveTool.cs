using System;

namespace Dsp.Live.Protocol
{
    /// <summary>
    /// Marks a public static method as a tool. Its parameters are the tool's arguments: one without a
    /// default value is required. What it returns is the answer: an <see cref="Answer"/>, or any object,
    /// which is written as JSON. A method that returns an <see cref="System.Collections.IEnumerator"/>
    /// runs over several frames; the <see cref="Answer"/> it yields ends it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class LiveToolAttribute : Attribute
    {
        public LiveToolAttribute(string name, string description)
        {
            Name = name;
            Description = description;
        }

        public string Name { get; }

        public string Description { get; }
    }

    /// <summary>Describes one argument of a tool.</summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class ArgAttribute : Attribute
    {
        public ArgAttribute(string description)
        {
            Description = description;
        }

        public string Description { get; }
    }

    /// <summary>Marks a public static method without arguments that runs when its tools are replaced, to undo what they hooked into.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class LiveUnloadAttribute : Attribute
    {
    }

    /// <summary>A problem to tell the caller in plain words, without a stack trace.</summary>
    public class ToolException : Exception
    {
        public ToolException(string message)
            : base(message)
        {
        }
    }

    /// <summary>A tool's answer: data written as JSON, and optionally a picture.</summary>
    public sealed class Answer
    {
        public Answer(object? data, byte[]? picture = null, string pictureType = "image/png")
        {
            Data = data;
            Picture = picture;
            PictureType = pictureType;
        }

        public object? Data { get; }

        public byte[]? Picture { get; }

        public string PictureType { get; }
    }
}
