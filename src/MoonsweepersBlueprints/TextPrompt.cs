namespace MoonsweepersBlueprints
{
    // A one-line text input read from the keyboard, used to name and rename blueprints.
    internal class TextPrompt
    {
        public enum Result { None, Confirmed, Cancelled }

        private const int MaxLength = 40;

        public string Text { get; private set; } = "";

        public void Start(string initialText) => Text = initialText ?? "";

        public Result Update()
        {
            if (Keys.Escape)
                return Result.Cancelled;
            if (Keys.Enter)
                return Text.Trim().Length > 0 ? Result.Confirmed : Result.None;
            if (Keys.Keyboard.backspaceKey.wasPressedThisFrame && Text.Length > 0)
                Text = Text.Substring(0, Text.Length - 1);
            Text += Keys.TypedText();
            if (Text.Length > MaxLength)
                Text = Text.Substring(0, MaxLength);
            return Result.None;
        }

        public string Line(string label) => $"{label}: <noparse>{Text}</noparse>_";
    }
}
