namespace Racing
{
    public static class TimeFormat
    {
        /// <summary>Formats seconds as m:ss.ff, or dashes for "no time".</summary>
        public static string Format(float seconds)
        {
            if (seconds < 0f) return "-:--.--";
            int minutes = (int)(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return $"{minutes}:{rest:00.00}";
        }
    }
}
