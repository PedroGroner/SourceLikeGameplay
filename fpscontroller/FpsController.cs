using Godot;
using System;

public struct HeadBobData{
		public float HeadBobMoveAmount; 
		public float HeadBobFrequency;
		public float HeadBobTime;
	}
public struct MovementState{
		public float MaxStepHeight;
		public bool wasSnappedToStairs; 
		public long lastFloorTime; 
	}

public partial class FpsController : CharacterBody3D
{
	// Exports gerais
	[Export] public float Sensibility = 0.005f;
	[Export] public float JumpVelocity = 6.2f;
	[Export] public bool AutoBhop = true;
	[Export] float AirCap = 0.85f;
	[Export] float AirAccel = 800.0f;
	[Export] float AirMoveSpeed = 500.0f;
	[Export] public float WalkSpeed = 7.0f;
	[Export] public float SprintSpeed = 8.9f;
	[Export] public float GroundAccel = 14.0f;
	[Export] public float GroundDecel = 10.0f;
	[Export] public float GroundFriction = 6.0f;
	
	// fim da região
	
	// região de variaveis
	public HeadBobData headBob = new HeadBobData{
		 HeadBobMoveAmount = 0.06f,
		 HeadBobFrequency = 2.4f,
		 HeadBobTime = 0.0f,
	};
	public MovementState moveData = new MovementState{
		  MaxStepHeight = 0.5f,
		  wasSnappedToStairs = false,
		  lastFloorTime = 0,
	};
	
	//const float HeadBobMoveAmount = 0.06f; 
	//const float HeadBobFrequency = 2.4f;
	//float HeadBobTime = 0.0f;
	

	//float MaxStepHeight = 0.5f;
	//bool wasSnappedToStairs = false; 
	//long lastFloorTime = 0; 
	
	private Vector3 _wishDir = Vector3.Zero;
	
	public float _GetMoveSpeed(){
		if(Input.IsActionPressed("sprint")){
			return SprintSpeed;
		}
		else{
			return WalkSpeed;
		}
	}
	
	public override void _Ready(){
		var worldModel = GetNode<Node3D>("WorldModel");
		foreach (VisualInstance3D child in worldModel.FindChildren("*", "VisualInstance3D")){
			child.SetLayerMaskValue(1, false);
			child.SetLayerMaskValue(2, true);
		}
	}
	
	public override void _UnhandledInput(InputEvent @event){
		if (@event is InputEventMouseButton mouseEvent){
			if(mouseEvent.Pressed){
				Input.MouseMode = Input.MouseModeEnum.Captured;
			}
		}
		else if(@event.IsActionPressed("ui_cancel")){
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}
		if (Input.MouseMode == Input.MouseModeEnum.Captured){
			if(@event is InputEventMouseMotion mouseMotion){
				RotateY(-mouseMotion.Relative.X * Sensibility);
				var camera = GetNode<Camera3D>("HEad/CameraSmooth/Camera3D");
				camera.RotateX(-mouseMotion.Relative.Y * Sensibility);
				
				Vector3 cameraRotation = camera.Rotation;
				cameraRotation.X = Mathf.Clamp(cameraRotation.X, Mathf.DegToRad(-90), Mathf.DegToRad(90));
				camera.Rotation = cameraRotation;
			}
		}
	}
	
	public void _HeadBobEffect(float delta){
		headBob.HeadBobTime += delta * Velocity.Length();
		var camera = GetNode<Camera3D>("HEad/CameraSmooth/Camera3D");
		camera.Position = new Vector3(
			(float)Mathf.Cos(headBob.HeadBobTime * headBob.HeadBobFrequency * 0.5f) * headBob.HeadBobMoveAmount,
			(float)Mathf.Sin(headBob.HeadBobTime * headBob.HeadBobFrequency) * headBob.HeadBobMoveAmount,
			0
		);
	}
	
	private Vector3? savedCameraGlobalPos = null;

	public void SaveCameraPosForSmoothing(){
		if(savedCameraGlobalPos == null){
			savedCameraGlobalPos = GetNode<Node3D>("HEad/CameraSmooth").GlobalPosition;
		}
	}

	public void SlideCameraSmoothBackToOrigin(double delta)
	{
		if (savedCameraGlobalPos == null)
		{
			return;
		}

		Node3D cameraSmooth = GetNode<Node3D>("HEad/CameraSmooth");
		Vector3 globalPos = cameraSmooth.GlobalPosition;
		globalPos.Y = savedCameraGlobalPos.Value.Y;
		cameraSmooth.GlobalPosition = globalPos;

		Vector3 localPos = cameraSmooth.Position;
		localPos.Y = Mathf.Clamp(localPos.Y, -0.7f, 0.7f);

		float moveAmount = Mathf.Max(
			Velocity.Length() * (float)delta,
			(WalkSpeed / 2.0f) * (float)delta
		);

		localPos.Y = Mathf.MoveToward(localPos.Y, 0.0f, moveAmount);
		cameraSmooth.Position = localPos;

		savedCameraGlobalPos = cameraSmooth.GlobalPosition;

		if (Mathf.IsZeroApprox(cameraSmooth.Position.Y))
		{
			savedCameraGlobalPos = null;
		}
	}
	
	public bool IsSurfaceTooSteep(Vector3 normal){
		double maxSlopeAngDot = new Vector3(0, 1, 0).Rotated(new Vector3(1.0f, 0, 0), Mathf.DegToRad(45.0f)).Dot(new Vector3(0, 1, 0));
		if (normal.Dot(new Vector3(0,1,0)) < maxSlopeAngDot){
			return true;
		}
		return false;
	}
	
	public bool _RunBodyTestMotion(Transform3D from, Vector3 motion, PhysicsTestMotionResult3D result){
		if (result == null){
			result = new PhysicsTestMotionResult3D();
		}
		PhysicsTestMotionParameters3D parameters = new PhysicsTestMotionParameters3D();
		parameters.From = from;
		parameters.Motion = motion;
		return PhysicsServer3D.BodyTestMotion(GetRid(), parameters, result);
	}

	public void _ClipVelocity(Vector3 normal, float overbounce, float delta){
		Vector3 velocity = Velocity;
		float backoff = velocity.Dot(normal) * overbounce;
		if (backoff >= 0){
			Vector3 change = normal * backoff;
			velocity -= change;
		}
		
		float adjust = velocity.Dot(normal);
		if (adjust > 0.0f){
			velocity -= normal * adjust;
		}
		Velocity = velocity;
	}
	
	public void _HandleAirPhysics(double delta){
		Vector3 velocity = Velocity;
		velocity.Y -= (float)ProjectSettings.GetSetting("physics/3d/default_gravity") * (float)delta;
		float curSpeedInWishDir = velocity.Dot(_wishDir);
		float cappedSpeed = Mathf.Min((AirMoveSpeed * _wishDir).Length(), AirCap);
		float addSpeedTillCap = cappedSpeed - curSpeedInWishDir;
		if(addSpeedTillCap > 0){
			float accelSpeed = AirAccel * AirMoveSpeed * (float)delta;
			accelSpeed = Mathf.Min(accelSpeed, addSpeedTillCap);
			velocity += accelSpeed * _wishDir;
		}
		Velocity = velocity;
		if( IsOnWall()){
			if (IsSurfaceTooSteep(GetWallNormal())){
				MotionMode = MotionModeEnum.Floating;
			}
			else {
				MotionMode = MotionModeEnum.Grounded;
			}
			_ClipVelocity(GetWallNormal(), 1.0f, (float)delta);
		}
		Velocity = velocity;
	}

	public void _HandleGroundPhysics(double delta){
		Vector3 velocity = Velocity;
		Vector3 wishDirFlat = new Vector3(_wishDir.X, 0 , _wishDir.Z).Normalized();
		float curSpeedInWishDir = velocity.Dot(wishDirFlat);
		float addSpeedTillCap = _GetMoveSpeed() - curSpeedInWishDir;
		if (addSpeedTillCap > 0){
			float accelSpeed = GroundAccel * (float)delta * _GetMoveSpeed();
			accelSpeed = Mathf.Min(accelSpeed, addSpeedTillCap);
			velocity += accelSpeed * _wishDir;
		}
		
		float control = Mathf.Max(velocity.Length(), GroundDecel);
		float drop = control * GroundFriction * (float)delta;
		float NewSpeed = Mathf.Max(velocity.Length() - drop , 0.0f);
		if (velocity.Length() > 0.0f){
			NewSpeed /= velocity.Length();
		} 
		velocity *= NewSpeed;
		Velocity = velocity;
		_HeadBobEffect((float) delta);
	}
	
	public void SnapDownToStairsCheck(){
		bool LastFrameOnFloor = ((long)Engine.GetPhysicsFrames() - moveData.lastFloorTime) == 1;
		RayCast3D ray = GetNode<RayCast3D>("StairsBelowRayCast3D");
		bool floorBelow = ray.IsColliding() && !IsSurfaceTooSteep(ray.GetCollisionNormal()); 
		if (!IsOnFloor() && Velocity.Y <= 0 && (LastFrameOnFloor || moveData.wasSnappedToStairs) && floorBelow){
			var BodyTestResult = new PhysicsTestMotionResult3D();
			if (_RunBodyTestMotion(GlobalTransform, new Vector3(0, -moveData.MaxStepHeight, 0), BodyTestResult)){
				 SaveCameraPosForSmoothing();
				float translate_y = BodyTestResult.GetTravel().Y;
				Vector3 pos = GlobalPosition;
				pos.Y += translate_y;
				GlobalPosition = pos;
				ApplyFloorSnap();
				moveData.wasSnappedToStairs = true;
			}
		}
		else moveData.wasSnappedToStairs = false;
	}

	public bool SnapUpStairsCheck(double delta)
	{
		if (!IsOnFloor() && !moveData.wasSnappedToStairs) return false;

		Vector3 expectedMoveMotion = Velocity * new Vector3(1, 0, 1) * (float)delta;
		Transform3D stepPosWithClearance = GlobalTransform.Translated(expectedMoveMotion + new Vector3(0, moveData.MaxStepHeight * 2, 0));
		PhysicsTestMotionResult3D downCheckResult = new PhysicsTestMotionResult3D();

		if (_RunBodyTestMotion(stepPosWithClearance, new Vector3(0, -moveData.MaxStepHeight * 2, 0), downCheckResult))
		{
			float stepHeight = (stepPosWithClearance.Origin.Y + downCheckResult.GetTravel().Y) - GlobalPosition.Y;
			if (stepHeight > moveData.MaxStepHeight || stepHeight < 0.01f) return false;

			RayCast3D stairsAheadRay = GetNode<RayCast3D>("StairsAheadRayCast3D");
			stairsAheadRay.GlobalPosition = downCheckResult.GetCollisionPoint() + new Vector3(0, moveData.MaxStepHeight, 0) + expectedMoveMotion.Normalized() * 0.1f;
			stairsAheadRay.ForceRaycastUpdate();

			if (stairsAheadRay.IsColliding() && !IsSurfaceTooSteep(stairsAheadRay.GetCollisionNormal()))
			{
				SaveCameraPosForSmoothing();
				GlobalPosition = stepPosWithClearance.Origin + downCheckResult.GetTravel();
				ApplyFloorSnap();
				moveData.wasSnappedToStairs = true;
				return true;
			}
		}
		return false;
	}

	public override void _PhysicsProcess(double delta){
		Vector3 velocity = Velocity;
		if (!IsOnFloor()){
			float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
			velocity.Y -= gravity * (float)delta;
		}
		if (IsOnFloor() && (Input.IsActionJustPressed("jump") || (AutoBhop && Input.IsActionPressed("jump")))){
			velocity.Y = JumpVelocity;
		}
	
		if (IsOnFloor()){
			_HandleGroundPhysics(delta);
			moveData.lastFloorTime = (long)Engine.GetPhysicsFrames();
		}
		else{
			_HandleAirPhysics(delta);
		}

		Vector2 inputDir = Input.GetVector("left", "right", "up", "down").Normalized();
		_wishDir = GlobalTransform.Basis * new Vector3(inputDir.X, 0, inputDir.Y);

		if (_wishDir != Vector3.Zero){
			velocity.X = _wishDir.X * WalkSpeed;
			velocity.Z = _wishDir.Z * WalkSpeed;
		}
		else{
			velocity.X = Mathf.MoveToward(Velocity.X, 0, WalkSpeed);
			velocity.Z = Mathf.MoveToward(Velocity.Z, 0, WalkSpeed);
		}

		Velocity = velocity;
		MoveAndSlide();
		SnapDownToStairsCheck();
		SnapUpStairsCheck(delta);
		
		
		SlideCameraSmoothBackToOrigin(delta);
		SaveCameraPosForSmoothing();
	}
}
