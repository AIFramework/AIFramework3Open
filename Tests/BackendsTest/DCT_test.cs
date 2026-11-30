using AI.BackEnds.DSP.NWaves.Transforms;
using AI.DataStructs.Algebraic;
using AI.DSP.DSPCore;
using System;
using System.Windows.Forms;

namespace BackendsTest
{
    public partial class DCT_test : Form
    {
        public DCT_test()
        {
            InitializeComponent();


            t = Vector.SeqBeginsWithZero(0.0001, 1).CutAndZero(4096);

            st = t.Transform(x=>Math.Sin(6.28*160*x));
        }

        Vector st;
        Vector t;

        private void DCT_test_Load(object sender, EventArgs e)
        {
            
        }

        // Сигнал
        private void button1_Click(object sender, EventArgs e)
        {
            chartVisual1.PlotBlack(t, st);
        }

        private void button2_Click(object sender, EventArgs e)
        {
            chartVisual1.PlotBlack(new Vector(AI.SignalProcessing.Dct.Forward(st.ToArray())));
        }

        private void button4_Click(object sender, EventArgs e)
        {
            chartVisual1.PlotBlack(new Vector(AI.SignalProcessing.Dct.Forward(st.ToArray(), orthonormal: true)[..(st.Count / 10)]));
        }

        private void button3_Click(object sender, EventArgs e)
        {
            chartVisual1.PlotBlack(new Vector(AI.SignalProcessing.Dct.Forward(st.ToArray(), orthonormal: true)));
        }
    }
}
