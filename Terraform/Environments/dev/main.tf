# terraform/environments/dev/main.tf

terraform {
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 5.0"
    }
  }
}

provider "aws" {
  region = "us-east-1" # Muscat/Middle East (UAE) region
}

# 1. Security Group - The "Firewall" for your DB
resource "aws_security_group" "rds_sg" {
  name        = "telcocore-rds-sg"
  description = "Allow PostgreSQL traffic"

  # WARNING: In production, limit this to your API's IP or VPC CIDR.
  # For the POC, we allow your local IP.
  ingress {
    from_port   = 5432
    to_port     = 5432
    protocol    = "tcp"
    cidr_blocks = ["0.0.0.0/0"] # Replace with your actual IP for safety!
  }

  egress {
    from_port   = 0
    to_port     = 0
    protocol    = "-1"
    cidr_blocks = ["0.0.0.0/0"]
  }
}

# 2. The RDS Instance (Free Tier Settings)
resource "aws_db_instance" "telcocore_db" {
  identifier           = "telcocore-subscriber-db"
  engine               = "postgres"
  engine_version       = "15.17"      # Modern version for .NET 8
  instance_class       = "db.t4g.micro" # FREE TIER ELIGIBLE (check your region)
  allocated_storage     = 20         # 20GB is the Free Tier limit
  storage_type         = "gp3"       # Better performance than gp2
  
  db_name              = "subscriberdb"
  username             = "telco_admin"
  password             = "nikhilpassword#1106" # Use variables in real life!

  # Critical Free Tier Settings:
  multi_az             = false       # MUST be false to stay free
  publicly_accessible  = false        # Set to true only for local POC access
  skip_final_snapshot  = true        # Avoid storage costs after 'terraform destroy'
  
  vpc_security_group_ids = [aws_security_group.rds_sg.id]

  tags = {
    Name        = "TelcoCore-Dev-DB"
    Environment = "Dev"
    Project     = "TelcoCore"
  }
}

# 3. Output the connection string for your appsettings.json
output "rds_endpoint" {
  value = aws_db_instance.telcocore_db.endpoint
}

 # 1. The Search Engine (Data Source)
data "aws_ami" "latest_al2023_arm" {
  most_recent = true
  owners      = ["amazon"]

  filter {
    name   = "name"
    values = ["al2023-ami-*-arm64"]
  }

  filter {
    name   = "architecture"
    values = ["arm64"]
  }
}

# 2. The Implementation (EC2)
resource "aws_instance" "bastion" {
  ami           = data.aws_ami.latest_al2023_arm.id
  instance_type = "t4g.small" 

  vpc_security_group_ids      = [aws_security_group.bastion_sg.id]
  associate_public_ip_address = true
  
  # CRITICAL: If you haven't created 'telcocore-key' in the console, 
  # comment this out or create it now.
  key_name = "telcocore-key" 

  tags = {
    Name = "TelcoCore-Bastion-JumpBox"
  }
}

# 4. Security Group for the Bastion (The "Door" to AWS)
resource "aws_security_group" "bastion_sg" {
  name        = "telcocore-bastion-sg"
  description = "Allow SSH for Tunneling"

  ingress {
    from_port   = 22
    to_port     = 22
    protocol    = "tcp"
    cidr_blocks = ["0.0.0.0/0"] # Open for POC; lock this later
  }

  egress {
    from_port   = 0
    to_port     = 0
    protocol    = "-1"
    cidr_blocks = ["0.0.0.0/0"]
  }
}

# 5. The "Bridge" rule: Allow the Bastion to talk to the RDS
resource "aws_security_group_rule" "allow_bastion_to_rds" {
  type                     = "ingress"
  from_port                = 5432
  to_port                  = 5432
  protocol                 = "tcp"
  source_security_group_id = aws_security_group.bastion_sg.id
  security_group_id        = aws_security_group.rds_sg.id
}