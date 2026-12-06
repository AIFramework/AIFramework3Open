using AI.BackEnds.DSP.NWaves.Utils;
using AI.BackEnds.DSP.NWaves.Windows;
using AI.DSP.FIR;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace AI.BackEnds.DSP.NWaves.Filters.Fda
{
    /// <summary>
    /// Статический класс, предоставляющий основные методы для анализа и проектирования фильтров.
    /// Оконные КИХ — адаптеры над <see cref="FirWin"/> (частоты в долях частоты дискретизации, без нормировки), равноволновые — над <see cref="AI.DSP.FIR.Remez"/>.
    /// </summary>
    [Serializable]

    public static class DesignFilter
    {
        /// <summary>
        /// Метод создания идеального КИХ-фильтра нижних частот с использованием метода весового окна с функцией sin(x)/x
        /// </summary>
        /// <param name="order"></param>
        /// <param name="freq"></param>
        /// <param name="window"></param>
        /// <returns></returns>
        public static double[] FirWinLp(int order, double freq, WindowTypes window = WindowTypes.Blackman)
        {
            Guard.AgainstEvenNumber(order, "Порядок фильтра");
            return FirWin.Design(order, [freq], Window.OfType(window, order).ToDoubles(), passZero: true, scale: false, fs: 1).ToArray();
        }

        /// <summary>
        /// Метод создания идеального КИХ-фильтра верхних частот с использованием метода весового окна с функцией sin(x)/x
        /// </summary>
        /// <param name="order"></param>
        /// <param name="freq"></param>
        /// <param name="window"></param>
        /// <returns></returns>
        public static double[] FirWinHp(int order, double freq, WindowTypes window = WindowTypes.Blackman)
        {
            Guard.AgainstEvenNumber(order, "Порядок фильтра");
            return FirWin.Design(order, [freq], Window.OfType(window, order).ToDoubles(), passZero: false, scale: false, fs: 1).ToArray();
        }

        /// <summary>
        /// Метод создания идеального полосового КИХ-фильтра с использованием метода весового окна с функцией sin(x)/x
        /// </summary>
        /// <param name="order"></param>
        /// <param name="freq1"></param>
        /// <param name="freq2"></param>
        /// <param name="window"></param>
        /// <returns></returns>
        public static double[] FirWinBp(int order, double freq1, double freq2, WindowTypes window = WindowTypes.Blackman)
        {
            Guard.AgainstEvenNumber(order, "Порядок фильтра");
            Guard.AgainstInvalidRange(freq1, freq2, "нижняя частота", "верхняя частота");
            return FirWin.Design(order, [freq1, freq2], Window.OfType(window, order).ToDoubles(), passZero: false, scale: false, fs: 1).ToArray();
        }

        /// <summary>
        /// Метод создания идеального режекторного КИХ-фильтра с использованием метода весового окна с функцией sin(x)/x
        /// </summary>
        /// <param name="order"></param>
        /// <param name="freq1"></param>
        /// <param name="freq2"></param>
        /// <param name="window"></param>
        /// <returns></returns>
        public static double[] FirWinBs(int order, double freq1, double freq2, WindowTypes window = WindowTypes.Blackman)
        {
            Guard.AgainstEvenNumber(order, "Порядок фильтра");
            Guard.AgainstInvalidRange(freq1, freq2, "нижняя частота", "верхняя частота");
            return FirWin.Design(order, [freq1, freq2], Window.OfType(window, order).ToDoubles(), passZero: true, scale: false, fs: 1).ToArray();
        }

        /// <summary>
        /// Design equiripple LP FIR filter using Remez (Parks-McClellan) algorithm
        /// </summary>
        /// <param name="order">Order</param>
        /// <param name="fp">Passband edge frequency</param>
        /// <param name="fa">Stopband edge frequency</param>
        /// <param name="wp">Passband weight</param>
        /// <param name="wa">Stopband weight</param>
        /// <returns>Filter kernel</returns>
        public static double[] FirEquirippleLp(int order, double fp, double fa, double wp, double wa)
        {
            return new AI.DSP.FIR.Remez(order, new[] { 0, fp, fa, 0.5 }, new[] { 1, 0.0 }, new[] { wp, wa }).Design();
        }

        /// <summary>
        /// Design equiripple HP FIR filter using Remez (Parks-McClellan) algorithm
        /// </summary>
        /// <param name="order">Order</param>
        /// <param name="fa">Stopband edge frequency</param>
        /// <param name="fp">Passband edge frequency</param>
        /// <param name="wa">Stopband weight</param>
        /// <param name="wp">Passband weight</param>
        /// <returns>Filter kernel</returns>
        public static double[] FirEquirippleHp(int order, double fa, double fp, double wa, double wp)
        {
            return new AI.DSP.FIR.Remez(order, new[] { 0, fa, fp, 0.5 }, new[] { 0, 1.0 }, new[] { wa, wp }).Design();
        }

        /// <summary>
        /// Design equiripple BP FIR filter using Remez (Parks-McClellan) algorithm
        /// </summary>
        /// <param name="order">Order</param>
        /// <param name="fa1">Left stopband edge frequency</param>
        /// <param name="fp1">Passband left edge frequency</param>
        /// <param name="fp2">Passband right edge frequency</param>
        /// <param name="fa2">Right stopband edge frequency</param>
        /// <param name="wa1">Left stopband weight</param>
        /// <param name="wp">Passband weight</param>
        /// <param name="wa2">Right stopband weight</param>
        /// <returns>Filter kernel</returns>
        public static double[] FirEquirippleBp(int order, double fa1, double fp1, double fp2, double fa2, double wa1, double wp, double wa2)
        {
            return new AI.DSP.FIR.Remez(order, new[] { 0, fa1, fp1, fp2, fa2, 0.5 }, new[] { 0, 1.0, 0 }, new[] { wa1, wp, wa2 }).Design();
        }

        /// <summary>
        /// Design equiripple BS FIR filter using Remez (Parks-McClellan) algorithm
        /// </summary>
        /// <param name="order">Order</param>
        /// <param name="fp1">Left passband edge frequency</param>
        /// <param name="fa1">Stopband left edge frequency</param>
        /// <param name="fa2">Stopband right edge frequency</param>
        /// <param name="fp2">Right passband edge frequency</param>
        /// <param name="wp1">Left passband weight</param>
        /// <param name="wa">Stopband weight</param>
        /// <param name="wp2">Right passband weight</param>
        /// <returns>Filter kernel</returns>
        public static double[] FirEquirippleBs(int order, double fp1, double fa1, double fa2, double fp2, double wp1, double wa, double wp2)
        {
            return new AI.DSP.FIR.Remez(order, new[] { 0, fp1, fa1, fa2, fp2, 0.5 }, new[] { 1, 0.0, 1 }, new[] { wp1, wa, wp2 }).Design();
        }
    }
}
