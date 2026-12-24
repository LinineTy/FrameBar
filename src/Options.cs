using System;

namespace FrameBar
{
    internal sealed class Options
    {
        public bool Demo;
        public bool NoElevate;
        public bool Elevated;
        public bool Preview;
        public bool AutoStart;
        public string PreviewPath = "";
        public string Theme = "";

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--demo") o.Demo = true;
                else if (a == "--no-elevate") o.NoElevate = true;
                else if (a == "--elevated") o.Elevated = true;
                else if (a == "--autostart") o.AutoStart = true;
                else if (a == "--preview" && i + 1 < args.Length)
                {
                    o.Preview = true;
                    o.PreviewPath = args[++i];
                }
                else if (a == "--theme" && i + 1 < args.Length)
                {
                    o.Theme = args[++i];
                }
            }
            return o;
        }
    }
}
