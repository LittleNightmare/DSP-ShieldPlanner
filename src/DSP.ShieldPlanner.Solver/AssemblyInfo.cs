using System.Runtime.CompilerServices;

// 回归测试需要对比「优化实现」与「暴力参照实现」的内部细节（覆盖追踪器、候选堆、CSR 桶序），
// 因此把内部类型开放给 SolverTest。运行时程序集不受影响（mod 只调用公开 API）。
[assembly: InternalsVisibleTo("SolverTest")]
