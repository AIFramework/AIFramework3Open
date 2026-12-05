using System;

namespace AI.ML.NeuralNetworks.V2.Ops;

/// <summary>
/// Для операции на устройстве тензора нет ядра: управляемые ядра работают только на CPU, а бэкенд устройства эту
/// операцию не зарегистрировал. Отказ вместо молчаливой подмены другой формулой или копирования на CPU.
/// </summary>
/// <remarks>
/// Пример — точная GELU (<c>GELU(approximate: "none")</c>) на CUDA: ядро GPU есть только у tanh-приближения.
/// Выход — вариант с ядром (<c>GELU(approximate: "tanh")</c>) или перенос тензора на CPU.
/// </remarks>
public sealed class NoKernelException : NotSupportedException
{
    /// <summary>Создаёт отказ.</summary>
    /// <param name="operation">Имя операции.</param>
    /// <param name="device">Устройство тензора.</param>
    public NoKernelException(string operation, Device device)
        : base($"Операция {operation} не реализована для устройства {device.Type}:{device.Index}: бэкенд не зарегистрировал ядро, " +
               "а управляемое ядро работает только на CPU. Перенесите тензор на CPU или выберите вариант операции с ядром " +
               "(для GELU — approximate: \"tanh\").")
    {
        Operation = operation;
        Device = device;
    }

    /// <summary>Имя операции.</summary>
    public string Operation { get; }

    /// <summary>Устройство, на котором нет ядра.</summary>
    public Device Device { get; }

    /// <summary>Бросает отказ, если тензор не на CPU (управляемое ядро может только там).</summary>
    /// <param name="operation">Имя операции.</param>
    /// <param name="tensor">Вход операции.</param>
    internal static void ThrowIfNotCpu(string operation, Tensor tensor)
    {
        if (tensor.Device.Type != DeviceType.Cpu) throw new NoKernelException(operation, tensor.Device);
    }
}
