const { defineConfig } = require('@playwright/test');

module.exports = defineConfig({
    testDir: './tests',
    fullyParallel: false,
    workers: 1,
    timeout: 120_000,
    reporter: 'list',
    snapshotPathTemplate: '{testDir}/screenshots/{arg}{ext}',
    use: {
        baseURL: 'http://localhost:5144',
        channel: 'msedge',
        headless: true,
        reducedMotion: 'reduce',
        viewport: { width: 1280, height: 900 },
        screenshot: 'only-on-failure'
    },
    webServer: {
        command: 'dotnet run --project ../BimContour.Web.Gallery/BimContour.Web.Gallery.csproj -c Debug --launch-profile http',
        url: 'http://localhost:5144',
        reuseExistingServer: true,
        timeout: 180_000
    }
});
