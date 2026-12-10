using Xunit;

// Las pruebas de WPF crean vistas de HelixToolkit en hilos STA propios. Al
// correr clases en paralelo, esas vistas compiten por estado estático de WPF
// y de Helix y fallaban de forma intermitente (ArgumentOutOfRangeException),
// también antes de T-12.06. Se ejecutan en serie para que sean deterministas.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
