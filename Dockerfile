# Build from the repo root:  docker build -t chameleon-server .
# The server references Chameleon.Common, Humanizer, Ats and the samples in src/Chameleon.Server/samples,
# so the whole src/ tree is needed at build time.

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Node for the client build (Vite 8 needs Node 20.19+ or 22.12+).
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl gnupg \
    && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - \
    && apt-get install -y --no-install-recommends nodejs \
    && rm -rf /var/lib/apt/lists/*

COPY src/ src/
COPY dotnet-tools.json ./

# The client bundle (app.js, app.css) goes to src/Chameleon.Server/WebRoot/js. It is gitignored,
# so it has to be built here; publish then copies it into the image.
RUN dotnet tool restore \
    && cd src/Chameleon.Client \
    && npm ci \
    && npm run build

RUN dotnet publish src/Chameleon.Server/Chameleon.Server.fsproj \
        -c Release \
        -o /out \
        --no-self-contained \
        -p:UseAppHost=false \
        -p:IsTransformWebConfigDisabled=true

# Runtime: the Debian-based ASP.NET image, plus TeX Live for the CV and cover-letter PDFs.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime

# latexmk plus the packages the CV and cover-letter templates load
# (article, geometry, color, hyperref, fontenc, charter).
RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        latexmk \
        texlive-latex-base \
        texlive-latex-recommended \
        texlive-latex-extra \
        texlive-fonts-recommended \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /out/ ./

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Latex__TexBin=""

EXPOSE 8080
ENTRYPOINT ["dotnet", "Chameleon.Server.dll"]
