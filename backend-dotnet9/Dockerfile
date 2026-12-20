# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy project file(s) and restore dependencies first for better layer caching
COPY *.csproj ./
RUN dotnet restore

# Copy the rest of the source code and publish
COPY . ./
RUN dotnet publish -c Release -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

# Create the uploads directory so static file serving and volume mounts work out of the box
RUN mkdir -p /app/uploads

# Copy published output from build stage
COPY --from=build /app/publish ./

# Default dynamic port (can be overridden by .env or docker-compose environment)
ENV PORT=5000
ENV ASPNETCORE_ENVIRONMENT=Production

EXPOSE 5000

# Run the compiled ASP.NET Core 9 assembly dynamically (matches any *.csproj name)
ENTRYPOINT ["sh", "-c", "exec dotnet \"$(ls /app/*.dll | grep -v '\\.Views\\.dll$' | head -n 1)\""]