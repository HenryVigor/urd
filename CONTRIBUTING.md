# Contributing

Honestly, this file will be pretty rough for the time being. I really don't know
much about managing public repos, and I'm not really sure what will work on
which types of dev environments, so at least while the app is in its early
stages, this file isn't going to be much more than just scribbled reminders for
myself of my dev process in case I take a long break.

TL;DR: Apologies if any important info is incorrect, absent, or otherwise
unhelpful.

## Overview

This is a .NET MAUI app with a Vue/Vite app inside it (located in `vue-app/`).
The Vue app is used for frontend and a local EmbedIO API server is used as the
backend. npm is used, and is the primary package manager for the Vue app. There
is a `package.json` in the project root as well as in the Vue app directory.

## Setup

### Install Dependencies

```
npm i && npm --prefix vue-app i
```

## Debugging

### Ensure Vite Dev Server is Running

```
npm run dev
```

### Misc

`Urd.csproj` has an adb command for debugging on a physical Android device
plugged in via USB. It works on my dev machine with my AYN Thor. I haven't
really tested any other device configurations yet.

While debugging, the app uploaded to the device has the Application ID
`com.hank.urd.debug`.

## Test Releases

You can upload a test release to the device with the Application ID
`com.hank.urd.releasetest` to test a release build without overwriting your
device's production copy of the app.

### Build the Frontend

```
npm --prefix vue-app run build
```

### Build and Upload the App

```
dotnet build -t:Run -f net10.0-android -c Release -p:ReleaseTest=true
```

## Linting

### Formatting

```
npm run format
```

### Format Backend or Frontend Only

```
npm run format:backend
```

```
npm run format:frontend
```

### Spellcheck

```
npm run spellcheck
```

### Dependency Check

```
npx knip
```
