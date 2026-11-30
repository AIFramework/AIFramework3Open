using AI.BackEnds.DSP.NWaves.Utils;
using AI.SignalProcessing;
using System;
using System.Linq;

namespace AI.BackEnds.DSP.NWaves.Windows
{
    /// <summary>
    /// Factory class generating various types of Оконная функцияs
    /// </summary>
    public static class Window
    {
        /// <summary>
        /// Main factory method
        /// </summary>
        /// <param name="type">Window type</param>
        /// <param name="length">Window length</param>
        /// <param name="parameters"></param>
        /// <returns></returns>
        public static float[] OfType(WindowTypes type, int length, params object[] parameters)
        {
            switch (type)
            {
                case WindowTypes.Triangular:
                    return Triangular(length);

                case WindowTypes.Hamming:
                    return Hamming(length);

                case WindowTypes.Blackman:
                    return Blackman(length);

                case WindowTypes.Hann:
                    return Hann(length);

                case WindowTypes.Gaussian:
                    return Gaussian(length);

                case WindowTypes.Kaiser:
                    return parameters.Length > 0 ? Kaiser(length, (double)parameters[0]) : Kaiser(length);

                case WindowTypes.Kbd:
                    return parameters.Length > 0 ? Kbd(length, (double)parameters[0]) : Kbd(length);

                case WindowTypes.BartlettHann:
                    return BartlettHann(length);

                case WindowTypes.Lanczos:
                    return Lanczos(length);

                case WindowTypes.PowerOfSine:
                    return parameters.Length > 0 ? PowerOfSine(length, (double)parameters[0]) : PowerOfSine(length);

                case WindowTypes.Flattop:
                    return Flattop(length);

                case WindowTypes.Liftering:
                    return parameters.Length > 0 ? Liftering(length, (int)parameters[0]) : Liftering(length);

                default:
                    return Rectangular(length);
            }
        }

        // Все окна, кроме лифтера, — адаптеры над AI.SignalProcessing.WindowFunctions (единственная реализация, формулы scipy).

        private static float[] Narrow(double[] w) => Array.ConvertAll(w, v => (float)v);

        /// <summary>Rectangular window</summary>
        public static float[] Rectangular(int length) => Narrow(WindowFunctions.Rectangular(length));

        /// <summary>Triangular window (scipy triang)</summary>
        public static float[] Triangular(int length) => Narrow(WindowFunctions.Triangular(length));

        /// <summary>Hamming window (0,53836 / 0,46164)</summary>
        public static float[] Hamming(int length) => Narrow(WindowFunctions.Hamming(length));

        /// <summary>Blackman window</summary>
        public static float[] Blackman(int length) => Narrow(WindowFunctions.Blackman(length));

        /// <summary>Hann window</summary>
        public static float[] Hann(int length) => Narrow(WindowFunctions.Hann(length));

        /// <summary>Gaussian window, σ = 0,2·(n − 1)</summary>
        public static float[] Gaussian(int length) =>
            Narrow(WindowFunctions.Gaussian(length, length > 1 ? 0.2 * (length - 1) : 1));

        /// <summary>Kaiser window</summary>
        /// <param name="length">Length of the window</param>
        /// <param name="alpha">Параметр β окна Кайзера</param>
        public static float[] Kaiser(int length, double alpha = 12.0) => Narrow(WindowFunctions.Kaiser(length, alpha));

        /// <summary>Kaiser-Bessel Derived window (β = π·α)</summary>
        public static float[] Kbd(int length, double alpha = 4.0) =>
            Narrow(WindowFunctions.KaiserBesselDerived(length, Math.PI * alpha));

        /// <summary>Bartlett-Hann window</summary>
        public static float[] BartlettHann(int length) => Narrow(WindowFunctions.BartlettHann(length));

        /// <summary>Lanczos window</summary>
        public static float[] Lanczos(int length) => Narrow(WindowFunctions.Lanczos(length));

        /// <summary>Sin-beta window: sin(πk/n)^α (периодическая форма)</summary>
        public static float[] PowerOfSine(int length, double alpha = 1.5) =>
            Narrow(WindowFunctions.PowerOfSine(length, alpha, periodic: true));

        /// <summary>Flat-top window (коэффициенты scipy flattop)</summary>
        public static float[] Flattop(int length) => Narrow(WindowFunctions.FlatTop(length));

        /// <summary>
        /// Cepstrum liftering.
        /// </summary>
        /// <param name="length">Length of the window</param>
        /// <param name="l">Denominator in liftering formula</param>
        public static float[] Liftering(int length, int l = 22)
        {
            if (l <= 0)
            {
                return Rectangular(length);
            }

            return Enumerable.Range(0, length)
                             .Select(i => 1 + (l * Math.Sin(Math.PI * i / l) / 2))
                             .ToFloats();
        }
    }
}
