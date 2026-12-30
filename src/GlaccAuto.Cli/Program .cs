using GlaccAuto.Core.Glacc;

// ── 从环境变量恢复凭据（GitHub Secrets 注入，日志里不会回显）──
string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";

var cred = new GlaccCredentials
{
    Phone = Env("GLACC_PHONE"),
    Sub = Env("GLACC_SUB"),
    AccessToken = Env("GLACC_ACCESS_TOKEN"),
    RefreshToken = Env("GLACC_REFRESH_TOKEN"),
    InstallSalt = Env("GLACC_INSTALL_SALT"),
    ObtainedAt = 0,   // 强制 refresh，避免用到可能过期的旧 JWT
    ExpiresIn = 7200,
};

if (cred.Phone == "" || cred.RefreshToken == "" || cred.InstallSalt == "")
{
    Console.Error.WriteLine("缺少必要的 Secrets：GLACC_PHONE / GLACC_REFRESH_TOKEN / GLACC_INSTALL_SALT");
    return 1;
}

var auth = new GlaccAuthClient(cred);
var session = new GlaccSession(cred, auth, () => 3);
var game = new GlaccGameClient(cred, session);

// 1) 刷新 JWT
var jwt = await session.EnsureJwtAsync(force: true);
if (!jwt.Ok)
{
    Console.Error.WriteLine($"JWT 刷新失败：NeedRelogin={jwt.NeedRelogin} Error={jwt.Error}");
    return 2;
}
Console.WriteLine("JWT OK");

// 2) 拉任务阶段
var stagesRes = await game.GetTaskStagesAsync(accept: l => l is { Count: > 0 });
if (!stagesRes.Ok)
{
    Console.Error.WriteLine($"拉任务失败：{stagesRes.Reason} {stagesRes.Detail}");
    return 3;
}
foreach (var s in stagesRes.Value!)
    Console.WriteLine($"阶段 taskId={s.TaskId} {s.Name} {s.StageCurrent}/{s.StageSum}");

// 3) 逐阶段推送
foreach (var s in stagesRes.Value!)
{
    if (s.StageCurrent >= s.StageSum) { Console.WriteLine($"taskId={s.TaskId} 已满，跳过"); continue; }
    var push = await game.PushTaskAsync(s.TaskId);
    Console.WriteLine(push.Ok
        ? $"taskId={s.TaskId} 推送成功 +{push.Value!.AddScore}（{push.Value.TaskName}）"
        : $"taskId={s.TaskId} 推送失败 {push.Reason} {push.Detail}");
}

// 4) 查余额
var wallet = await game.GetWalletScoreAsync();
if (wallet.Ok) Console.WriteLine($"余额 score={wallet.Value}，约 {wallet.Value / 80} 分钟");
else Console.WriteLine($"查余额失败 {wallet.Reason} {wallet.Detail}");

return 0;
