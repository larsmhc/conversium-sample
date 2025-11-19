# Use the .NET 7 SDK as the base image
FROM mcr.microsoft.com/dotnet/sdk:7.0 AS build-env
WORKDIR /app

# Copy the .csproj and restore any dependencies (via dotnet restore)
COPY *.csproj ./
RUN dotnet restore

# Copy the rest of the files and build the app
COPY . ./
COPY /Prompt/ChatPrompt_Genesis.txt ./
RUN ls -la /app # This will list the contents of the /app directory during build
RUN dotnet publish -c Release -o out

# Copy the specific file to the out directory 
COPY Prompt/ChatPrompt_Genesis.txt out/Prompt/
COPY Prompt/TransactionPromptAssistant.txt out/Prompt/
COPY Prompt/TransactionPromptUser.txt out/Prompt/
COPY Prompt/UserIntentPrompt.txt out/Prompt/
COPY Json/ChatJson.json out/Json/


# Build the runtime image
FROM mcr.microsoft.com/dotnet/aspnet:7.0
WORKDIR /app
COPY --from=build-env /app/out .
EXPOSE 80
ENTRYPOINT ["dotnet", "stardust.dll"]
