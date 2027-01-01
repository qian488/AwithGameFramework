# ParticleLab protocol

Keep editable protocol sources and the compatibility baseline here, outside the engine project. Add schema.json and baseline.json, then run:

powershell -File tools/game.ps1 protocol -Name ParticleLab
powershell -File tools/game.ps1 protocol -Name ParticleLab -Check

The generated GameProtocol.cs is written to the Application Runtime/Generated/Protocol directory. Do not edit generated output.
