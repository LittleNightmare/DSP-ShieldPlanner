using System.Security;
using System.Security.Permissions;

// 配合 NuGet 的 publicized `DysonSphereProgram.GameLibs` 使用：
// 该引用程序集把游戏私有/受保护成员改写成了 public，编译期可直接访问；
// 但运行时加载的真实 Assembly-CSharp.dll 里这些成员仍是 private/protected，
// Mono 的 JIT 会抛 FieldAccessException / MethodAccessException。
// 下面两个特性是 DSP/BepInEx 社区标准写法，让运行时跳过访问校验（UXAssist 等主流 mod 同款）。
[module: UnverifiableCode]
#pragma warning disable CS0618
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore CS0618
