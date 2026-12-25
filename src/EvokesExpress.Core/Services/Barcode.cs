using System;
using System.Text;

namespace EvokesExpress.Core.Services
{
    /// <summary>Draws Code 128 (set B) barcodes as SVG, which prints sharply at any size.</summary>
    public static class Barcode
    {
        private const int StartB = 104;
        private const int Stop = 106;
        private const int QuietZone = 10;

        /// <summary>Widths of the bars and gaps of symbols 0 to 106, starting with a bar.</summary>
        private static readonly string[] Patterns = (
            "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 " +
            "123122 123221 223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 " +
            "232121 111323 131123 131321 112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 113321 133121 " +
            "313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 314111 221411 431111 111224 " +
            "111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 " +
            "111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 131141 114113 " +
            "114311 411113 411311 113141 114131 311141 411131 211412 211214 211232 2331112").Split(' ');

        public static string Svg(string text)
        {
            var bars = new StringBuilder();
            var x = QuietZone;
            foreach (var symbol in Symbols(text))
            {
                var isBar = true;
                foreach (var c in Patterns[symbol])
                {
                    var width = c - '0';
                    if (isBar) { bars.Append("M" + x + " 0h" + width + "v1h-" + width + "z"); }
                    x += width;
                    isBar = !isBar;
                }
            }
            return "<svg class=\"barcode\" xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 " + (x + QuietZone)
                + " 1\" preserveAspectRatio=\"none\" shape-rendering=\"crispEdges\" aria-hidden=\"true\"><path d=\"" + bars + "\"/></svg>";
        }

        private static int[] Symbols(string text)
        {
            if (string.IsNullOrEmpty(text)) { throw new ArgumentException("A barcode needs text."); }
            var symbols = new int[text.Length + 3];
            symbols[0] = StartB;
            var sum = StartB;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] < ' ' || text[i] > '~') { throw new ArgumentException("A barcode can hold only plain letters, numbers and signs."); }
                symbols[i + 1] = text[i] - ' ';
                sum += symbols[i + 1] * (i + 1);
            }
            symbols[text.Length + 1] = sum % 103;
            symbols[text.Length + 2] = Stop;
            return symbols;
        }
    }
}
