using GlaccAuto.Core.Glacc;
using System.Text;

string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";
var summary = new StringBuilder();

var cred = new GlaccCredentials
{
    Phone = Env("GLACC_PHONE"),
    Sub = Env("GLACC_SUB"),
    AccessToken = Env("GLACC_ACCESS_TOKEN"),
    RefreshToken = Env("GLACC_REFRESH_TOKEN"),
    InstallSalt = Env("GLACC_INSTALL_SALT"),
    ObtainedAt = 0,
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
    summary.AppendLine($"❌ JWT 刷新失败：NeedRelogin={jwt.NeedRelogin} Error={jwt.Error}");
    WriteSummary(summary.ToString());
    Console.Error.WriteLine(summary.ToString());
    return 2;
}
summary.AppendLine("✅ JWT 刷新成功");

// 2) 拉任务阶段
var stagesRes = await game.GetTaskStagesAsync(accept: l => l is { Count: > 0 });
if (!stagesRes.Ok)
{
    summary.AppendLine($"❌ 拉任务失败：{stagesRes.Reason} {stagesRes.Detail}");
    WriteSummary(summary.ToString());
    Console.Error.WriteLine(summary.ToString());
    return 3;
}
summary.AppendLine($"📋 任务阶段 {stagesRes.Value!.Count} 个");

// 3) 逐阶段推送
var pushed = 0;
foreach (var s in stagesRes.Value!)
{
    if (s.StageCurrent >= s.StageSum)
    {
        summary.AppendLine($"⏭️ taskId={s.TaskId} {s.Name} 已满（{s.StageCurrent}/{s.StageSum}）跳过");
        continue;
    }
    var push = await game.PushTaskAsync(s.TaskId);
    if (push.Ok)
    {
        pushed++;
        summary.AppendLine($"✅ taskId={s.TaskId} 推送成功 +{push.Value!.AddScore}（{push.Value.TaskName}）");
    }
    else
    {
        summary.AppendLine($"❌ taskId={s.TaskId} 推送失败 {push.Reason} {push.Detail}");
    }
}

// 4) 查余额
var wallet = await game.GetWalletScoreAsync();
if (wallet.Ok)
    summary.AppendLine($"💰 余额 score={wallet.Value}，约 {wallet.Value / 80} 分钟");
else
    summary.AppendLine($"⚠️ 查余额失败 {wallet.Reason} {wallet.Detail}");

summary.AppendLine($"本次推送成功 {pushed} 个任务");
WriteSummary(summary.ToString());
Console.WriteLine(summary.ToString());
return 0;

static void WriteSummary(string text)
{
    // 写到文件，供 workflow 读取做推送
    var path = Environment.GetEnvironmentVariable("GLACC_SUMMARY_PATH") ?? "claim-summary.txt";
    File.WriteAllText(path, text, Encoding.UTF8);
}
