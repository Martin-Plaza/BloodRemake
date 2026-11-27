\# Blood Remake — Project Instructions



\## Project objective



Develop a modern fully 3D FPS inspired by Blood (1997),

preserving its gameplay identity while modernizing

its graphical presentation.



The visual target is inspired by Doom (2016).



The first milestone is a small playable vertical slice.



\## Reference implementation



\- Source: references/NBlood/

\- Initial analysis: docs/01-repository-analysis.md

\- Target gameplay reference: Blood 1.21

\- NBlood extensions are excluded unless approved.



\## Reference rules



\- Never modify NBlood.

\- Treat NBlood as a technical reference.

\- Do not assume all source files share the same license.

\- Do not copy restricted source code.

\- Do not redistribute proprietary original assets.

\- Distinguish verified behavior from hypotheses.



\## Architecture principles



\- Prefer composition over inheritance.

\- Separate gameplay rules from visual presentation.

\- Avoid unnecessary global mutable state.

\- Keep gameplay systems modular.

\- Use data-driven configurations where appropriate.

\- Avoid premature abstraction and overengineering.

\- Design systems for incremental implementation.



\## Research workflow



Before implementing a gameplay mechanic:



1\. Read the relevant project documentation.

2\. Identify the corresponding reference subsystem.

3\. Document observable behavior and parameters.

4\. Identify uncertainties and dependencies.

5\. Propose an implementation plan.

6\. Request approval for architectural decisions.

7\. Implement and validate.

8\. Update the documentation.



\## Documentation rules



\- Write documentation in Spanish.

\- Write source code identifiers in English.

\- Include source file and function references.

\- Record relevant technical decisions.

\- Never present assumptions as verified facts.



\## Current project status



Phase 0: Research and preparation.



The game engine has not been selected.



Do not scaffold a game engine project until approved.



Do not install dependencies without approval.

