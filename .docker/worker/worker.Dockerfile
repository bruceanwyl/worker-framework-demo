FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/FiniteStateMachine/FiniteStateMachine.csproj src/FiniteStateMachine/
COPY src/WorkerFramework/WorkerFramework.csproj src/WorkerFramework/
COPY src/WorkerDemo/WorkerDemo.csproj src/WorkerDemo/
RUN dotnet restore src/WorkerDemo/WorkerDemo.csproj
COPY src/ src/
RUN dotnet publish src/WorkerDemo/WorkerDemo.csproj -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out/ ./
ENTRYPOINT ["dotnet", "WorkerDemo.dll"]
CMD ["--DataRoot=/data"]
