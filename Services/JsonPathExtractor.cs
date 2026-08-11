using System;
using System.Text.Json;
using System.Collections.Generic;
using System.Text;

namespace NewDesk.Services;

public static class JsonPathExtractor
{
    public static bool TryExtract(string json, string path, out string value)
    {
        value = string.Empty;
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var current = doc.RootElement;

            if (!TryTokenize(path.Trim(), out List<PathToken> tokens)) return false;
            foreach (PathToken token in tokens)
            {
                if (token.PropertyName != null)
                {
                    if (current.ValueKind == JsonValueKind.Object && current.TryGetProperty(token.PropertyName, out var nextProp))
                    {
                        current = nextProp;
                    }
                    else
                    {
                        return false;
                    }
                }

                else if (token.ArrayIndex.HasValue)
                {
                    int arrayIndex = token.ArrayIndex.Value;
                    if (current.ValueKind == JsonValueKind.Array && arrayIndex < current.GetArrayLength())
                    {
                        current = current[arrayIndex];
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            value = current.ValueKind switch
            {
                JsonValueKind.String => current.GetString() ?? string.Empty,
                JsonValueKind.Number => current.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => current.GetRawText()
            };

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryTokenize(string path, out List<PathToken> tokens)
    {
        tokens = [];
        if (path.Length == 0 || path[0] != '$') return false;
        int index = 1;
        while (index < path.Length)
        {
            if (path[index] == '.')
            {
                index++;
                int start = index;
                while (index < path.Length && path[index] is not ('.' or '[')) index++;
                if (index == start) return false;
                tokens.Add(new PathToken(path[start..index], null));
                continue;
            }

            if (path[index] != '[') return false;
            index++;
            if (index >= path.Length) return false;
            if (path[index] is '\'' or '"')
            {
                char quote = path[index++];
                var builder = new StringBuilder();
                bool closed = false;
                while (index < path.Length)
                {
                    char character = path[index++];
                    if (character == '\\' && index < path.Length)
                    {
                        builder.Append(path[index++]);
                        continue;
                    }
                    if (character == quote)
                    {
                        closed = true;
                        break;
                    }
                    builder.Append(character);
                }
                if (!closed || index >= path.Length || path[index++] != ']') return false;
                tokens.Add(new PathToken(builder.ToString(), null));
                continue;
            }

            int numberStart = index;
            while (index < path.Length && char.IsDigit(path[index])) index++;
            if (numberStart == index || index >= path.Length || path[index++] != ']' ||
                !int.TryParse(path[numberStart..(index - 1)], out int arrayIndex)) return false;
            tokens.Add(new PathToken(null, arrayIndex));
        }
        return true;
    }

    private readonly record struct PathToken(string? PropertyName, int? ArrayIndex);
}
