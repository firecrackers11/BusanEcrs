using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SpeedPlayer;
using SpeedPlayer.Factory;
using SpeedPlayer.Processing;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Core.Configuration;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Network.Gui;
using SpeedPlayer.Pipeline;
using SpeedPlayer.Services;
using ProtoBuf.Grpc.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using ProtoBuf.Grpc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using SpeedPlayer.Workers;
using SpeedPlayer.Hardware.TextOverlayMachine;
using SpeedPlayer.Hardware.ConerDataMachine;
using Serilog;

FFmpegInitializer.Initialize();

// WorkerService 호스트 빌더 생성
var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.WebHost.ConfigureKestrel(o =>
{
    // 기존 포트 설정 유지
    o.ListenAnyIP(50051, p => p.Protocols = HttpProtocols.Http2); // gRPC
    o.ListenLocalhost(5000,  p => p.Protocols = HttpProtocols.Http1); // 브라우저 테스트용

    // [추가] HTTP/2 KeepAlive 설정 (좀비 연결 방지 핵심)
    // 30초 동안 데이터 교환이 없으면 서버가 먼저 PING 프레임을 보냅니다.
    o.Limits.Http2.KeepAlivePingDelay = TimeSpan.FromSeconds(30);
    
    // PING을 보낸 후 10초 내에 클라이언트 응답(ACK)이 없으면 연결을 끊고 리소스를 정리합니다.
    o.Limits.Http2.KeepAlivePingTimeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddSystemd();

builder.Services.Configure<AppConfig>(builder.Configuration.GetSection("AppConfig"));

// [중요] CodeFirstGrpc 서비스 등록
builder.Services.AddCodeFirstGrpc();

builder.Services.AddSingleton<VideoChannelFactory>();
builder.Services.AddSingleton<MultiChannelManager>();
builder.Services.AddSingleton<MultiPlayerController>();
builder.Services.AddSingleton<NdiSourceFinder>();
builder.Services.AddSingleton<ICoreBackend, CoreBackend>();
builder.Services.AddSingleton<CommandDrivenCore>();
builder.Services.AddSingleton<RemoteServiceImpl>();
builder.Services.AddSingleton<ServerGuiAdapter>();
builder.Services.AddSingleton<EncoderServiceImpl>();
builder.Services.AddSingleton<TextOverlayAdapter>();
builder.Services.AddSingleton<TextOverlayMachineCommunication>();
builder.Services.AddSingleton<CornerDataController>();
builder.Services.AddSingleton<CornerDataAdapter>();

// Worker 서비스 등록
builder.Services.AddHostedService<SystemBootstrapper>();
builder.Services.AddHostedService<NdiReconnectionWorker>();

// 호스트 빌드 및 실행
var app = builder.Build();

// [핵심] 아답터 강제 기동 (이벤트 연결을 위해 필수)
app.Services.GetRequiredService<ServerGuiAdapter>();

app.MapGrpcService<RemoteServiceImpl>();
app.MapGrpcService<EncoderServiceImpl>();

app.MapGet("/", () => "SpeedPlayer Host Ready");

await app.RunAsync();