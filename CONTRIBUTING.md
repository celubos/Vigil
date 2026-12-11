# Contributing

Thanks for helping out!

## Run it

You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build src/Vigil
dotnet test tests/Vigil.Tests
```

The tests are safe to run while you use your PC: they lock a desktop you can't see.

## Don't lock yourself out

- Know your Windows password. `Ctrl+Alt+Del` and signing in always ends Vigil
- Test in a virtual machine if you change what happens when the countdown ends

## Where things are

- `src/Vigil/LockController.cs`: the lock, start to finish. Read this first
- `src/Vigil/Core`: everything without a window (keyboard, alarm, camera, alerts, settings)
- `src/Vigil/Views`: the windows (lock screen, setup, settings)
- `tests/Vigil.Tests`: the tests

## Pull requests

- One thing per pull request
- Say what you tested
- No new packages without asking first. Vigil has none
- Keep the words short and simple

I won't add anything that could lock people out, hide Vigil from whoever is using the PC, record sound, or send anything anywhere without the owner turning it on.
