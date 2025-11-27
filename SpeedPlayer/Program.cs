using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SpeedPlayer;
using SpeedPlayer.Factory;
using SpeedPlayer.Processing;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Core.Configuration;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Pipeline;
using SpeedPlayer.Services;

FFmpegInitializer.Initialize();

// WorkerService 호스트 빌더 생성
var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSystemd();

builder.Services.Configure<AppConfig>(builder.Configuration.GetSection("AppConfig"));

builder.Services.AddSingleton<VideoChannelFactory>();
builder.Services.AddSingleton<MultiChannelManager>();
builder.Services.AddSingleton<MultiPlayerController>();
builder.Services.AddSingleton<NdiSourceFinder>();
builder.Services.AddSingleton<ICoreBackend, CoreBackend>();
builder.Services.AddSingleton<CommandDrivenCore>();

// Worker 서비스 등록
builder.Services.AddHostedService<SystemBootstrapper>();

// 호스트 빌드 및 실행
var host = builder.Build();
await host.RunAsync();