using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using TBot.Ogame.Infrastructure.Enums;

namespace TBot.Ogame.Infrastructure.Models {
	public class LFTechs {
		//Humans
		public int? IntergalacticEnvoys { get; set; }
		public int? HighPerformanceExtractors { get; set; }
		public int? FusionDrives { get; set; }
		public int? StealthFieldGenerator { get; set; }
		public int? OrbitalDen { get; set; }
		public int? ResearchAI { get; set; }
		public int? HighPerformanceTerraformer { get; set; }
		public int? EnhancedProductionTechnologies { get; set; }
		public int? LightFighterMkII { get; set; }
		public int? CruiserMkII { get; set; }
		public int? ImprovedLabTechnology { get; set; }
		public int? PlasmaTerraformer { get; set; }
		public int? LowTemperatureDrives { get; set; }
		public int? BomberMkII { get; set; }
		public int? DestroyerMkII { get; set; }
		public int? BattlecruiserMkII { get; set; }
		public int? RobotAssistants { get; set; }
		public int? Supercomputer { get; set; }

		//Rocktal
		public int? VolcanicBatteries { get; set; }
		public int? AcousticScanning { get; set; }
		public int? HighEnergyPumpSystems { get; set; }
		public int? CargoHoldExpansionCivilianShips { get; set; }
		public int? MagmaPoweredProduction { get; set; }
		public int? GeothermalPowerPlants { get; set; }
		public int? DepthSounding { get; set; }
		public int? IonCrystalEnhancementHeavyFighter { get; set; }
		public int? ImprovedStellarator { get; set; }
		public int? HardenedDiamondDrillHeads { get; set; }
		public int? SeismicMiningTechnology { get; set; }
		public int? MagmaPoweredPumpSystems { get; set; }
		public int? IonCrystalModules { get; set; }
		public int? OptimisedSiloConstructionMethod { get; set; }
		public int? DiamondEnergyTransmitter { get; set; }
		public int? ObsidianShieldReinforcement { get; set; }
		public int? RuneShields { get; set; }
		public int? RocktalCollectorEnhancement { get; set; }

		//Mechas
		public int? CatalyserTechnology { get; set; }
		public int? PlasmaDrive { get; set; }
		public int? EfficiencyModule { get; set; }
		public int? DepotAI { get; set; }
		public int? GeneralOverhaulLightFighter { get; set; }
		public int? AutomatedTransportLines { get; set; }
		public int? ImprovedDroneAI { get; set; }
		public int? ExperimentalRecyclingTechnology { get; set; }
		public int? GeneralOverhaulCruiser { get; set; }
		public int? SlingshotAutopilot { get; set; }
		public int? HighTemperatureSuperconductors { get; set; }
		public int? GeneralOverhaulBattleship { get; set; }
		public int? ArtificialSwarmIntelligence { get; set; }
		public int? GeneralOverhaulBattlecruiser { get; set; }
		public int? GeneralOverhaulBomber { get; set; }
		public int? GeneralOverhaulDestroyer { get; set; }
		public int? ExperimentalWeaponsTechnology { get; set; }
		public int? MechanGeneralEnhancement { get; set; }

		//Kaelesh
		public int? HeatRecovery { get; set; }
		public int? SulphideProcess { get; set; }
		public int? PsionicNetwork { get; set; }
		public int? TelekineticTractorBeam { get; set; }
		public int? EnhancedSensorTechnology { get; set; }
		public int? NeuromodalCompressor { get; set; }
		public int? NeuroInterface { get; set; }
		public int? InterplanetaryAnalysisNetwork { get; set; }
		public int? OverclockingHeavyFighter { get; set; }
		public int? TelekineticDrive { get; set; }
		public int? SixthSense { get; set; }
		public int? Psychoharmoniser { get; set; }
		public int? EfficientSwarmIntelligence { get; set; }
		public int? OverclockingLargeCargo { get; set; }
		public int? GravitationSensors { get; set; }
		public int? OverclockingBattleship { get; set; }
		public int? PsionicShieldMatrix { get; set; }
		public int? KaeleshDiscovererEnhancement { get; set; }

		public LFTechs(int? intergalacticenvoys = null, int? highperformanceextractors = null, int? fusiondrives = null, int? stealthfieldgenerator = null, int? orbitalden = null, int? researchai = null, int? highperformanceterraformer = null, int? enhancedproductiontechnologies = null, int? lightfightermkii = null, int? cruisermkii = null, int? improvedlabtechnology = null, int? plasmaterraformer = null, int? lowtemperaturedrives = null, int? bombermkii = null, int? destroyermkii = null, int? battlecruisermkii = null, int? robotassistants = null, int? supercomputer = null, int? volcanicbatteries = null, int? acousticscanning = null, int? highenergypumpsystems = null, int? cargoholdexpansioncivilianships = null, int? magmapoweredproduction = null, int? geothermalpowerplants = null, int? depthsounding = null, int? ioncrystalenhancementheavyfighter = null, int? improvedstellarator = null, int? hardeneddiamonddrillheads = null, int? seismicminingtechnology = null, int? magmapoweredpumpsystems = null, int? ioncrystalmodules = null, int? optimisedsiloconstructionmethod = null, int? diamondenergytransmitter = null, int? obsidianshieldreinforcement = null, int? runeshields = null, int? rocktalcollectorenhancement = null, int? catalysertechnology = null, int? plasmadrive = null, int? efficiencymodule = null, int? depotai = null, int? generaloverhaullightfighter = null, int? automatedtransportlines = null, int? improveddroneai = null, int? experimentalrecyclingtechnology = null, int? generaloverhaulcruiser = null, int? slingshotautopilot = null, int? hightemperaturesuperconductors = null, int? generaloverhaulbattleship = null, int? artificialswarmintelligence = null, int? generaloverhaulbattlecruiser = null, int? generaloverhaulbomber = null, int? generaloverhauldestroyer = null, int? experimentalweaponstechnology = null, int? mechangeneralenhancement = null, int? heatrecovery = null, int? sulphideprocess = null, int? psionicnetwork = null, int? telekinetictractorbeam = null, int? enhancedsensortechnology = null, int? neuromodalcompressor = null, int? neurointerface = null, int? interplanetaryanalysisnetwork = null, int? overclockingheavyfighter = null, int? telekineticdrive = null, int? sixthsense = null, int? psychoharmoniser = null, int? efficientswarmintelligence = null, int? overclockinglargecargo = null, int? gravitationsensors = null, int? overclockingbattleship = null, int? psionicshieldmatrix = null, int? kaeleshdiscovererenhancement = null) {
			IntergalacticEnvoys = intergalacticenvoys;
			HighPerformanceExtractors = highperformanceextractors;
			FusionDrives = fusiondrives;
			StealthFieldGenerator = stealthfieldgenerator;
			OrbitalDen = orbitalden;
			ResearchAI = researchai;
			HighPerformanceTerraformer = highperformanceterraformer;
			EnhancedProductionTechnologies = enhancedproductiontechnologies;
			LightFighterMkII = lightfightermkii;
			CruiserMkII = cruisermkii;
			ImprovedLabTechnology = improvedlabtechnology;
			PlasmaTerraformer = plasmaterraformer;
			LowTemperatureDrives = lowtemperaturedrives;
			BomberMkII = bombermkii;
			DestroyerMkII = destroyermkii;
			BattlecruiserMkII = battlecruisermkii;
			RobotAssistants = robotassistants;
			Supercomputer = supercomputer;
			VolcanicBatteries = volcanicbatteries;
			AcousticScanning = acousticscanning;
			HighEnergyPumpSystems = highenergypumpsystems;
			CargoHoldExpansionCivilianShips = cargoholdexpansioncivilianships;
			MagmaPoweredProduction = magmapoweredproduction;
			GeothermalPowerPlants = geothermalpowerplants;
			DepthSounding = depthsounding;
			IonCrystalEnhancementHeavyFighter = ioncrystalenhancementheavyfighter;
			ImprovedStellarator = improvedstellarator;
			HardenedDiamondDrillHeads = hardeneddiamonddrillheads;
			SeismicMiningTechnology = seismicminingtechnology;
			MagmaPoweredPumpSystems = magmapoweredpumpsystems;
			IonCrystalModules = ioncrystalmodules;
			OptimisedSiloConstructionMethod = optimisedsiloconstructionmethod;
			DiamondEnergyTransmitter = diamondenergytransmitter;
			ObsidianShieldReinforcement = obsidianshieldreinforcement;
			RuneShields = runeshields;
			RocktalCollectorEnhancement = rocktalcollectorenhancement;
			CatalyserTechnology = catalysertechnology;
			PlasmaDrive = plasmadrive;
			EfficiencyModule = efficiencymodule;
			DepotAI = depotai;
			GeneralOverhaulLightFighter = generaloverhaullightfighter;
			AutomatedTransportLines = automatedtransportlines;
			ImprovedDroneAI = improveddroneai;
			ExperimentalRecyclingTechnology = experimentalrecyclingtechnology;
			GeneralOverhaulCruiser = generaloverhaulcruiser;
			SlingshotAutopilot = slingshotautopilot;
			HighTemperatureSuperconductors = hightemperaturesuperconductors;
			GeneralOverhaulBattleship = generaloverhaulbattleship;
			ArtificialSwarmIntelligence = artificialswarmintelligence;
			GeneralOverhaulBattlecruiser = generaloverhaulbattlecruiser;
			GeneralOverhaulBomber = generaloverhaulbomber;
			GeneralOverhaulDestroyer = generaloverhauldestroyer;
			ExperimentalWeaponsTechnology = experimentalweaponstechnology;
			MechanGeneralEnhancement = mechangeneralenhancement;
			HeatRecovery = heatrecovery;
			SulphideProcess = sulphideprocess;
			PsionicNetwork = psionicnetwork;
			TelekineticTractorBeam = telekinetictractorbeam;
			EnhancedSensorTechnology = enhancedsensortechnology;
			NeuromodalCompressor = neuromodalcompressor;
			NeuroInterface = neurointerface;
			InterplanetaryAnalysisNetwork = interplanetaryanalysisnetwork;
			OverclockingHeavyFighter = overclockingheavyfighter;
			TelekineticDrive = telekineticdrive;
			SixthSense = sixthsense;
			Psychoharmoniser = psychoharmoniser;
			EfficientSwarmIntelligence = efficientswarmintelligence;
			OverclockingLargeCargo = overclockinglargecargo;
			GravitationSensors = gravitationsensors;
			OverclockingBattleship = overclockingbattleship;
			PsionicShieldMatrix = psionicshieldmatrix;
			KaeleshDiscovererEnhancement = kaeleshdiscovererenhancement;
		}

		public int GetLevel(LFTechno building) {
			int output = 0;
			foreach (PropertyInfo prop in GetType().GetProperties()) {
				if (prop.Name == building.ToString()) {
					object value = prop.GetValue(this, null);
					if (value is not null) {
						output = (int) prop.GetValue(this, null);
					}
				}
			}
			return output;
		}

		// ogamed only returns the techs the player picked in game; the others stay null (GetLevel hides that as 0).
		public bool IsSelected(LFTechno techno) {
			if (techno is LFTechno.None) {
				return false;
			}
			foreach (PropertyInfo prop in GetType().GetProperties()) {
				if (prop.Name == techno.ToString()) {
					return prop.GetValue(this, null) is not null;
				}
			}
			return false;
		}

		public LFTechs SetLevel(LFTechno buildable, int? level) {
			foreach (PropertyInfo prop in this.GetType().GetProperties()) {
				if (prop.Name == buildable.ToString()) {
					prop.SetValue(this, level);
				}
			}

			return this;
		}
	}

}
