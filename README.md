# <img src="https://spicesharp.github.io/SpiceSharp/api/images/logo_full.svg" width="45px" /> Spice# (SpiceSharp)

Spice# is a Spice circuit simulator written in C#. The framework is made to be compatible with the original Berkeley Spice simulator, but bugs have been squashed and features can and will probably will be added.

## Documentation

You can find documentation at [https://spicesharp.github.io/SpiceSharp/](https://spicesharp.github.io/SpiceSharp/). There you can find a guide for **getting started**, as well as more information about:

- Supported types of analysis.
- The general structure of Spice#.
- A tutorial on how to implement your own *custom* model equations (prerequisite knowledge needed).
- An example of changing parameters during simulation.
- etc.

## Quickstart

Simulating a circuit is relatively straightforward. For example:

```csharp
using System;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;

namespace SpiceSimulation
{
    class Program
    {
        static void Main(string[] args)
        {
            // Build the circuit
            var ckt = new Circuit(
                new VoltageSource("V1", "in", "0", 0.0),
                new Resistor("R1", "in", "out", 1.0e3),
                new Resistor("R2", "out", "0", 2.0e3)
                );

            // Create a DC sweep and register to the event for exporting simulation data
            var dc = new DC("dc", "V1", 0.0, 5.0, 0.001);

            // Run the simulation
            foreach (int exportType in dc.Run(ckt))
            {
                Console.WriteLine(dc.GetVoltage("out"))
            }
        }
    }
}
```

Most standard Spice-components are available, and building your own custom components is also possible!

## Installation

Spice# is available as a **NuGet Package**.

[![NuGet Downloads](https://img.shields.io/nuget/dt/SpiceSharp?label=Spice%23)](https://www.nuget.org/packages/SpiceSharp/)

## Contribution

I am open for contributions, but with the following constraints:

- All commits must be verified ([About commit signature verification](https://docs.github.com/en/authentication/managing-commit-signature-verification/about-commit-signature-verification)).
- If you file a pull request, it must be to the `development` branch.
  - A pull request from `development` to `master` will happen at regular intervals, and are typically one-way.
  - The only exception for PRs to the `master` branch are in the event of hot fixes, after which a merge with the `development` branch will happen. This process should be a rare occurrence.
  - When the `master` branch is ready for the next version (core library or generator), a tag is added to the relevant commit.
- All pull requests must be reviewed by the main author.
  - Try to keep commits relatively small where possible to make it as obvious as possible as to what has changed.

**Strategic vision**

This library represents the core library. The aim is to keep this library relatively small while still allowing it to be used on its own for relatively simple projects. I made a selection of the more basic models that most SPICE simulators support. In addition, you can use the following points as a guide:

- The solver is considered a core feature (e.g., sparse, KLU solver).
- Managing compute and memory is considered a core feature (e.g., multithreading).
- Simulations are mostly considered a core feature (e.g., OP, DC, transient, AC, ...).
- Elementary devices are considered a core feature (e.g., RLC, delays and ideal transmission line). There is some grey zone here (e.g., BJT, MOS, JFET) where my main goal is mostly demonstration on how to organize Spice# model entities and behaviors.
- Specialized models are **not** considered a core feature (e.g., BSIM models or other transistor models, device physics based models, ...).
- Anything that involves parsing is **not** considered a core feature (e.g., SPICE netlist or value parser, Verilog-A, ...). Please refer to the [Spice# parser](https://github.com/SpiceSharp/SpiceSharpParser) if you wish to parse netlists.
- If you wish to implement a larger feature, please consider starting a discussion or issue first to see if your work fits in the strategic vision of this project.

## Current build status

|    | Status |
|:---|-------:|
| Windows | ![Windows Tests](https://github.com/SpiceSharp/SpiceSharp/workflows/Windows%20Tests/badge.svg) |
| MacOS | ![MacOS Tests](https://github.com/SpiceSharp/SpiceSharp/workflows/MacOS%20Tests/badge.svg) |
| Linux/Ubuntu | ![Linux Tests](https://github.com/SpiceSharp/SpiceSharp/workflows/Linux%20Tests/badge.svg) |

## Aim of Spice#?

Spice# aims to be:

- A **Library** rather than a standalone piece of software like most simulators currently are.
- **Accessible** for both the amateur and advanced electronics enthusiast (and perhaps professional designer). In order to decrease the hurdle, a [Spice# parser](https://github.com/SpiceSharp/SpiceSharpParser) is also being developed. This also includes it being cross-platform (.NET and Mono).
- **Compatible** with the *original Spice 3f5* software (without the bugs). There's a reason why this has become the industry standard.
- **Customizable** with custom simulations, custom models, integration methods, solver, etc.
- **Performance**, but still completely managed code. Nobody wants a slow simulator.

## What Spice# is not

Having been implemented in the .NET framework does have some limitations. Unmanaged C/C++ code can often be optimized more than managed code.
