using System;
using System.Text.RegularExpressions;

namespace CppPilot
{
    // Expressions the AI may evaluate while the debugger is paused. The native expression
    // evaluator can change the program: assignments, increments, function calls, new and delete
    // are refused, so an evaluation only reads values.
    internal static class VisualStudioDebuggerExpressions
    {
        internal const int MaximumExpressionLength = 500;
        internal const int MaximumMembers = 50;
        internal const int MaximumFrame = 64;
        internal const int EvaluationTimeoutMilliseconds = 5000;

        // A trailing format specifier, such as ",x", ",10", ",s8", or ",na".
        private static readonly Regex FormatSpecifier = new Regex(@",\s*!?[A-Za-z0-9]{1,8}\s*$", RegexOptions.CultureInvariant);

        // A call: a name, a closing parenthesis, or a closing bracket followed by "(".
        private static readonly Regex Call = new Regex(@"(?<name>[A-Za-z_][A-Za-z0-9_]*|[\)\]])\s*\(", RegexOptions.CultureInvariant);

        private static readonly Regex ChangingKeyword = new Regex(@"\b(new|delete|throw|co_await|co_yield)\b", RegexOptions.CultureInvariant);

        // Returns why the expression cannot be evaluated, or null.
        internal static string? Validate(string? expression)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                return "expression is required.";
            }
            if (expression!.Length > MaximumExpressionLength)
            {
                return "expression must have at most " + MaximumExpressionLength + " characters.";
            }
            if (expression.IndexOfAny(new[] { '\r', '\n', ';', '{', '}', '"', '\'' }) >= 0)
            {
                return "expression must be a single C++ expression without statements, braces, or string and character literals.";
            }

            var body = FormatSpecifier.Replace(expression, string.Empty);
            if (body.Contains("++") || body.Contains("--"))
            {
                return "Increments and decrements change the program: evaluate the variable itself.";
            }
            for (var index = 0; index < body.Length; index++)
            {
                if (body[index] != '=')
                {
                    continue;
                }
                var previous = index > 0 ? body[index - 1] : ' ';
                var next = index + 1 < body.Length ? body[index + 1] : ' ';
                var beforePrevious = index > 1 ? body[index - 2] : ' ';
                var comparison = next == '='
                    || previous == '='
                    || previous == '!'
                    || ((previous == '<' || previous == '>') && beforePrevious != previous);
                if (!comparison)
                {
                    return "Assignments change the program: only read values.";
                }
            }
            foreach (Match match in Call.Matches(body))
            {
                var name = match.Groups["name"].Value;
                if (name != "sizeof" && name != "alignof")
                {
                    return "Function calls can change the program: read variables, members, and elements instead.";
                }
            }
            if (ChangingKeyword.IsMatch(body))
            {
                return "new, delete, and throw change the program: only read values.";
            }
            return null;
        }
    }
}
